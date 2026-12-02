import { referenceName, friendly, displayName } from "./market-view.js";
import { zonedField } from "./user-time.js";
import { userTime } from "./user-time-display.js";
import { setupRecForward, type RecForwardOptions } from "./rec-forward-view.js";
import {
  actorTransport,
  PendingCommand,
  type RequestCommand,
} from "./pending-command.js";
import {
  recInventoryAction,
  type RecDateContext,
} from "./rec-inventory-model.js";
import {
  amountText,
  prepareAmountDisplay,
  rationalText,
} from "./amount-display.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Pins = { referenceCatalogId: string; referenceRevisionId: string };
type Choice = Pins & { code: string; label?: string; name?: string };
type Party = { id: string; revision: number; name: string };
type Account = Pins & {
  id: string;
  bookId: string;
  legalEntityId: string;
  legalEntityRevision: number;
  registryCode: string;
  registryAccountReference: string;
};
type Segment = {
  lotId: string;
  registryLotReference: string;
  productCode: string;
  vintageFrom: string;
  vintageTo: string;
  from: string;
  to: string;
  state: string;
  allocationId: string | null;
  allocationRevision: number | null;
  quantity: unknown;
};
type Delivery = Pins & {
  id: string;
  tradeId: string;
  tradeRevision: number;
  sideSlot: number;
  productCode: string;
  vintageFrom: string;
  vintageTo: string;
  deliveryFrom: string;
  deliveryTo: string;
  remaining: unknown;
};
type Directory = {
  ownerId: string;
  context: { contextId: string; knownAt: string; effectiveOn: string };
  at: string;
  accounts: Account[];
  books: { id: string; name: string }[];
  legalEntities: Party[];
  counterparties: Party[];
  products: (Choice & { registryCode: string })[];
  registries: Choice[];
  evidenceSources: Choice[];
  purposes: Choice[];
  destinations: (Pins & {
    id: string;
    registryCode: string;
    registryAccountReference: string;
    label: string;
  })[];
  deliveryChoices: Delivery[];
  canConfigure: boolean;
  canRecord: boolean;
};
type Read = {
  ownerId: string;
  context: { contextId: string; knownAt: string; effectiveOn: string };
  at: string;
  account: Account;
  generation: number;
  segments: Segment[];
  balances: {
    productCode: string;
    available: unknown;
    allocated: unknown;
    transferred: unknown;
    retired: unknown;
  }[];
  history: {
    factId: string;
    revision: number;
    effectiveAt: string;
    knownAt: string;
    kind: string;
    from: string;
    to: string;
    evidenceSource: string | null;
    evidenceReference: string | null;
  }[];
  canRecord: boolean;
  deliveryChoices?: Delivery[];
};
type Receipt = {
  requestId: string;
  accountId?: string;
  changed: boolean;
  generation?: number;
  found?: boolean;
};
type Options = {
  zone: () => string;
  api: Api;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  identity: () => string;
  context: () => RecDateContext;
  changed: () => void;
  inventoryAvailable?: () => boolean;
  trading?: Omit<
    RecForwardOptions,
    "zone" | "api" | "act" | "busy" | "identity" | "changed"
  >;
};
const samePins = (a: Pins, b: Pins) =>
  a.referenceCatalogId === b.referenceCatalogId &&
  a.referenceRevisionId === b.referenceRevisionId;

export function setupRecInventory(host: HTMLElement, o: Options) {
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
  ) => {
    n.replaceChildren(
      new Option("Choose…", ""),
      ...rows.map((row) => new Option(row.label, row.value)),
    );
    n.value = "";
  };
  const grid = (parent: HTMLElement) => {
    const n = el("div");
    n.className = "schedule-fields";
    parent.append(n);
    return n;
  };
  const card = (title: string) => {
    const n = el("section");
    n.className = "card";
    n.append(el("h3", title));
    host.append(n);
    return n;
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
  host.setAttribute("data-own-controls", "");
  host.replaceChildren();
  const directoryCard = card("REC accounts and evidence");
  note(
    directoryCard,
    "Supplied evidence only. Record native certificate serials and eligibility separately from solar production. These commands do not issue, transfer or retire certificates in an external registry.",
  );
  const controls = grid(directoryCard),
    workingDate = input(
      controls,
      "Working REC inventory business date",
      "date",
    ),
    account = select(controls, "Certificate account");
  const refresh = button(directoryCard, "Read REC inventory date", async () =>
    load(),
  );
  note(
    directoryCard,
    "Working inventory reads use this explicit business date and current knowledge. A retained header context controls historical reads and disables writes. Financial market closes remain separate.",
  );
  const status = note(
    directoryCard,
    "Choose a business date and working or retained knowledge above.",
  );
  status.setAttribute("role", "status");
  const recovery = el("div");
  directoryCard.append(recovery);
  const readCard = card("Certificate inventory"),
    readOutput = el("div");
  readCard.append(readOutput);
  const evidenceCard = card("Record supplied inventory evidence"),
    form = el("form");
  evidenceCard.append(form);
  const fields = grid(form),
    kind = select(fields, "Inventory evidence action"),
    effective = input(fields, "Inventory evidence effective");
  choices(kind, [
    {
      value: "receipt",
      label: "Record issuance or incoming-transfer evidence",
    },
    {
      value: "allocate",
      label: "Allocate available serials to an exact booked REC delivery",
    },
    { value: "release", label: "Release an allocation" },
    {
      value: "transfer",
      label: "Record transfer evidence for allocated serials",
    },
    {
      value: "retire",
      label: "Record retirement evidence for available serials",
    },
  ]);
  const actionFields = grid(form),
    values = new Map<string, HTMLInputElement | HTMLSelectElement>();
  const record = button(form, "Record inventory evidence", async () => {
    if (!read || !directory || !read.canRecord)
      throw Error(
        "Load a writable certificate account before recording evidence.",
      );
    if (!form.reportValidity())
      throw Error("Complete the exact serial range and evidence fields.");
    const action = actionBody();
    await begin("rec/record", {
      context: inventoryContext(),
      ownerId: directory.ownerId,
      accountId: read.account.id,
      businessId: crypto.randomUUID(),
      expectedGeneration: read.generation,
      effectiveAt: effective.value,
      action,
    });
  });
  const configure = card("Configure certificate accounts"),
    accountForm = el("form");
  configure.append(accountForm);
  const configFields = grid(accountForm),
    configBook = select(configFields, "New certificate account book"),
    configEntity = select(configFields, "New certificate account legal entity"),
    configRegistry = select(configFields, "New certificate account registry"),
    configReference = input(configFields, "New registry account reference"),
    configAt = input(configFields, "Account configuration effective");
  const accountSave = button(
    accountForm,
    "Save certificate account",
    async () => {
      if (!directory?.canConfigure || !accountForm.reportValidity())
        throw Error("Complete the authorized account configuration.");
      const registry = directory.registries.find(
          (row) => pinKey(row) === configRegistry.value,
        ),
        entity = party(directory.legalEntities, configEntity.value);
      if (!registry || !entity)
        throw Error("Choose the exact registry and entity revision.");
      await begin("rec/account", {
        context: inventoryContext(),
        ownerId: directory.ownerId,
        accountId: crypto.randomUUID(),
        bookId: configBook.value,
        legalEntityId: entity.id,
        legalEntityRevision: entity.revision,
        referenceCatalogId: registry.referenceCatalogId,
        referenceRevisionId: registry.referenceRevisionId,
        registryCode: registry.code,
        registryAccountReference: configReference.value,
        effectiveAt: configAt.value,
      });
    },
  );
  const destinationForm = el("form");
  configure.append(
    el("h4", "Authorized transfer destinations"),
    destinationForm,
  );
  const destinationFields = grid(destinationForm),
    destinationRegistry = select(destinationFields, "Destination registry"),
    destinationParty = select(destinationFields, "Destination counterparty"),
    destinationReference = input(
      destinationFields,
      "Destination registry account reference",
    ),
    destinationAt = input(
      destinationFields,
      "Destination configuration effective",
    );
  const destinationSave = button(
    destinationForm,
    "Save transfer destination",
    async () => {
      if (!directory?.canConfigure || !destinationForm.reportValidity())
        throw Error("Complete the authorized destination configuration.");
      const registry = directory.registries.find(
          (row) => pinKey(row) === destinationRegistry.value,
        ),
        counterparty = party(directory.counterparties, destinationParty.value);
      if (!registry || !counterparty)
        throw Error(
          "Choose the exact destination registry and counterparty revision.",
        );
      await begin("rec/destination", {
        context: inventoryContext(),
        ownerId: directory.ownerId,
        destinationId: crypto.randomUUID(),
        counterpartyId: counterparty.id,
        counterpartyRevision: counterparty.revision,
        referenceCatalogId: registry.referenceCatalogId,
        referenceRevisionId: registry.referenceRevisionId,
        registryCode: registry.code,
        registryAccountReference: destinationReference.value,
        effectiveAt: destinationAt.value,
      });
    },
  );
  const times: Record<string, ReturnType<typeof zonedField>> = {
    "rec/record": zonedField(effective, o.zone, o.api),
    "rec/account": zonedField(configAt, o.zone, o.api),
    "rec/destination": zonedField(destinationAt, o.zone, o.api),
  };
  let directory: Directory | undefined,
    read: Read | undefined,
    generation = 0,
    edited = false,
    dateInitialized = false,
    loadedContext = "",
    selectedDate = "";
  function inventoryContext(): RecDateContext {
    const header = o.context();
    if (header.knowledgeMode === "retained") return header;
    if (!workingDate.value || !workingDate.reportValidity())
      throw Error("Choose the working REC inventory business date.");
    return { ...header, effectiveOn: workingDate.value };
  }
  function contextMatches(
    request: RecDateContext,
    result: { effectiveOn: string; contextId: string },
  ) {
    return (
      result.effectiveOn === request.effectiveOn &&
      !!result.contextId &&
      (request.knowledgeMode !== "retained" ||
        result.contextId === request.retained?.contextId)
    );
  }
  function requireLoaded() {
    if (!directory || loadedContext !== JSON.stringify(inventoryContext()))
      throw Error(
        "Read the changed inventory business date before using its accounts or evidence.",
      );
  }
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
          () => `openetrm.rec-evidence.${identity}`,
          () => sessionStorage,
        ),
        pending = new PendingCommand(
          (code) =>
            !!code &&
            !["request_failed", "response_unknown"].includes(code) &&
            !code.endsWith("_outcome_unknown"),
        );
      const saved = transport.read();
      if (saved?.path.startsWith("rec/") && saved.operationId && saved.body)
        pending.command = saved;
      result = { pending, transport };
      banks.set(identity, result);
    }
    return result;
  }
  button(recovery, "Check REC command", async () => {
    const holder = bank(),
      command = holder.pending.command;
    if (!command) return;
    const owner = o.identity(),
      body = command.body as { ownerId: string },
      receipt = await o.api<Receipt>("rec/status", {
        requestId: command.operationId,
        ownerId: body.ownerId,
      });
    if (receipt && receipt.found !== false) {
      holder.pending.clear();
      holder.transport.write(undefined);
      if (owner !== o.identity()) return;
      edited = false;
      await load();
      status.textContent = "The original REC evidence command is committed.";
    } else
      status.textContent =
        "No committed receipt is visible. Retry the original command with its original identity.";
    sync();
    o.changed();
  });
  button(recovery, "Retry REC command", async () => send(bank()));
  function pinKey(row: Choice) {
    return JSON.stringify([
      row.code,
      row.referenceCatalogId,
      row.referenceRevisionId,
    ]);
  }
  function party(rows: Party[], key: string) {
    return rows.find((row) => JSON.stringify([row.id, row.revision]) === key);
  }
  function forAccount<T extends Pins>(rows: T[]) {
    return read ? rows.filter((row) => samePins(row, read!.account)) : [];
  }
  function productName(code: string) {
    return referenceName(
      forAccount(directory?.products ?? []).find((p) => p.code === code)?.name,
      code,
    );
  }
  function addInput(key: string, title: string, type = "text") {
    const n = input(actionFields, title, type);
    values.set(key, n);
    return n;
  }
  function addSelect(
    key: string,
    title: string,
    rows: { value: string; label: string }[],
  ) {
    const n = select(actionFields, title);
    choices(n, rows);
    values.set(key, n);
    return n;
  }
  function renderAction() {
    values.clear();
    actionFields.replaceChildren();
    if (!read || !directory || !kind.value) return;
    const action = kind.value;
    if (action === "receipt") {
      addSelect(
        "productCode",
        "Receipt product",
        forAccount(directory.products)
          .filter((p) => p.registryCode === read!.account.registryCode)
          .map((p) => ({
            value: p.code,
            label: referenceName(p.name, p.code),
          })),
      );
      addInput("registryLotReference", "Registry lot reference");
      addInput("vintageFrom", "Generation vintage from", "date");
      addInput("vintageTo", "Generation vintage exclusive end", "date");
    } else {
      const states =
        action === "allocate" || action === "retire"
          ? ["available"]
          : ["allocated"];
      const segments = read.segments.filter((s) => states.includes(s.state));
      const selection = addSelect(
        "segment",
        "Saved serial segment",
        segments.map((s, i) => ({
          value: String(i),
          label: `${s.registryLotReference} · ${productName(s.productCode)} · [${s.from}, ${s.to}) · ${friendly(s.state)}`,
        })),
      );
      selection.onchange = () => {
        const segment = segments.find((_, i) => String(i) === selection.value);
        if (segment) {
          (values.get("from") as HTMLInputElement).value = segment.from;
          (values.get("to") as HTMLInputElement).value = segment.to;
        }
        edited = true;
        o.changed();
      };
    }
    addInput("from", "First included serial");
    addInput("to", "Exclusive end serial");
    if (action === "receipt")
      addSelect("receiptKind", "Receipt evidence kind", [
        { value: "issuance", label: "Supplied issuance evidence" },
        {
          value: "incoming_transfer",
          label: "Supplied incoming-transfer evidence",
        },
      ]);
    if (action === "allocate")
      addSelect(
        "deliveryId",
        "Exact booked REC delivery",
        forAccount(read.deliveryChoices ?? directory.deliveryChoices ?? []).map(
          (d) => ({
            value: d.id,
            label: `Trade revision ${d.tradeRevision} · side ${d.sideSlot} · ${productName(d.productCode)} · ${d.deliveryFrom} to ${d.deliveryTo}`,
          }),
        ),
      );
    if (action === "transfer")
      addSelect(
        "destinationId",
        "Authorized transfer destination",
        forAccount(directory.destinations)
          .filter((d) => d.registryCode === read!.account.registryCode)
          .map((d) => ({
            value: d.id,
            label: displayName(d.label ?? d.registryAccountReference),
          })),
      );
    if (action === "retire") {
      const beneficiary = addSelect("beneficiary", "Retirement beneficiary", [
        ...directory.legalEntities.map((p) => ({
          value: JSON.stringify(["legal_entity", p.id, p.revision]),
          label: `Legal entity · ${displayName(p.name)} · revision ${p.revision}`,
        })),
        ...directory.counterparties.map((p) => ({
          value: JSON.stringify(["counterparty", p.id, p.revision]),
          label: `Counterparty · ${displayName(p.name)} · revision ${p.revision}`,
        })),
      ]);
      beneficiary.required = true;
      addSelect(
        "purposeCode",
        "Retirement purpose",
        forAccount(directory.purposes).map((p) => ({
          value: p.code,
          label: referenceName(p.label ?? p.name, p.code),
        })),
      );
    }
    if (["receipt", "transfer", "retire"].includes(action)) {
      addSelect(
        "evidenceSource",
        "Evidence source",
        forAccount(directory.evidenceSources).map((p) => ({
          value: p.code,
          label: referenceName(p.label, p.code),
        })),
      );
      addInput("evidenceReference", "Evidence reference");
    }
  }
  function actionBody() {
    const data = Object.fromEntries(
      [...values].map(([key, n]) => [key, n.value]),
    ) as Record<string, unknown>;
    if (kind.value === "receipt") data.lotId = crypto.randomUUID();
    else {
      const states =
        kind.value === "allocate" || kind.value === "retire"
          ? ["available"]
          : ["allocated"];
      const segment = read!.segments
        .filter((s) => states.includes(s.state))
        .find((_, i) => String(i) === data.segment);
      if (!segment) throw Error("Select an eligible saved serial segment.");
      data.lotId = segment.lotId;
      if (["release", "transfer"].includes(kind.value)) {
        data.allocationId = segment.allocationId;
        data.allocationRevision = segment.allocationRevision;
      }
    }
    if (kind.value === "retire") {
      const beneficiary = JSON.parse(String(data.beneficiary)) as [
        string,
        string,
        number,
      ];
      data.beneficiaryKind = beneficiary[0];
      data.beneficiaryId = beneficiary[1];
      data.beneficiaryRevision = beneficiary[2];
    }
    return recInventoryAction(kind.value, data);
  }
  async function begin(path: string, body: Record<string, unknown>) {
    requireLoaded();
    const token = generation,
      owner = o.identity(),
      context = JSON.stringify(inventoryContext()),
      zone = o.zone(),
      effectiveAt = await times[path].instant();
    if (
      token !== generation ||
      owner !== o.identity() ||
      context !== JSON.stringify(inventoryContext()) ||
      zone !== o.zone()
    )
      throw Error(
        "The inventory request changed while resolving its effective time. Review it again.",
      );
    requireLoaded();
    body = { ...body, effectiveAt };
    const holder = bank();
    if (holder.pending.command)
      throw Error("Resolve the outstanding REC command first.");
    const requestId = crypto.randomUUID();
    holder.pending.begin(path, { ...body, requestId }, () => requestId);
    holder.transport.write(holder.pending.command);
    await send(holder);
  }
  async function send(holder: Bank) {
    const command = holder.pending.command;
    if (!command) return;
    const owner = o.identity(),
      context = JSON.stringify(o.context()),
      previous = holder.pending.sending();
    holder.transport.write(holder.pending.command);
    sync();
    try {
      const receipt = await o.api<Receipt>(command.path, command.body);
      holder.pending.clear();
      holder.transport.write(undefined);
      if (owner !== o.identity() || context !== JSON.stringify(o.context()))
        return;
      edited = false;
      await load();
      if (
        receipt.accountId &&
        directory?.accounts.some((a) => a.id === receipt.accountId)
      ) {
        account.value = receipt.accountId;
        await readAccount();
      }
      status.textContent = receipt.changed
        ? "REC evidence command recorded."
        : "The same REC evidence was already recorded.";
    } catch (error) {
      holder.pending.failed((error as { code?: string }).code, previous);
      holder.transport.write(holder.pending.command);
      throw error;
    } finally {
      sync();
      o.changed();
    }
  }
  function table(headers: string[], rows: (string | HTMLElement)[][]) {
    const wrap = el("div");
    wrap.className = "table-wrap";
    const table = el("table"),
      head = el("tr");
    for (const title of headers) head.append(el("th", title));
    table.append(head);
    for (const cells of rows) {
      const row = el("tr");
      for (const value of cells) {
        const cell = el("td");
        cell.append(value);
        row.append(cell);
      }
      table.append(row);
    }
    wrap.append(table);
    readOutput.append(wrap);
  }
  const quantity = (value: unknown) => {
    const text = rationalText(value);
    return text === null ? "Unavailable" : amountText(text, "quantity");
  };
  async function readAccount() {
    read = undefined;
    readOutput.replaceChildren();
    renderAction();
    if (!account.value) {
      sync();
      return;
    }
    requireLoaded();
    const context = inventoryContext(),
      token = ++generation,
      owner = o.identity(),
      result = await o.api<Read>("rec/read", {
        context,
        accountId: account.value,
      });
    if (
      token !== generation ||
      owner !== o.identity() ||
      JSON.stringify(context) !== JSON.stringify(inventoryContext())
    )
      return;
    if (
      result.account.id !== account.value ||
      result.ownerId !== directory?.ownerId ||
      !contextMatches(context, result.context)
    )
      throw Error(
        "The inventory read does not match this certificate account.",
      );
    await prepareAmountDisplay(
      {
        segments: result.segments.map((s) => ({ quantity: s.quantity })),
        balances: result.balances.map((b) => ({
          available: { quantity: b.available },
          allocated: { quantity: b.allocated },
          transferred: { quantity: b.transferred },
          retired: { quantity: b.retired },
        })),
      },
      (body) => o.api<string[]>("amounts/display", body),
    );
    if (token !== generation || owner !== o.identity()) return;
    read = result;
    table(
      ["Product", "Available", "Allocated", "Transferred", "Retired"],
      result.balances.map((b) => [
        productName(b.productCode),
        quantity(b.available),
        quantity(b.allocated),
        quantity(b.transferred),
        quantity(b.retired),
      ]),
    );
    table(
      [
        "Registry lot",
        "Product",
        "Vintage from",
        "Vintage exclusive end",
        "First included",
        "Exclusive end",
        "State",
        "Native quantity",
      ],
      result.segments.map((s) => [
        s.registryLotReference,
        productName(s.productCode),
        s.vintageFrom,
        s.vintageTo,
        s.from,
        s.to,
        friendly(s.state),
        quantity(s.quantity),
      ]),
    );
    table(
      [
        "Evidence kind",
        "Revision",
        "First included serial",
        "Exclusive end serial",
        "Evidence source",
        "Evidence reference",
        "Effective",
        "Known",
      ],
      result.history.map((f) => [
        friendly(f.kind),
        String(f.revision),
        f.from,
        f.to,
        f.evidenceSource
          ? referenceName(
              forAccount(directory!.evidenceSources).find(
                (s) => s.code === f.evidenceSource,
              )?.label,
              f.evidenceSource,
            )
          : "—",
        f.evidenceReference ?? "—",
        userTime(f.effectiveAt, o.zone()),
        userTime(f.knownAt, o.zone()),
      ]),
    );
    status.replaceChildren(
      userTime(result.at, o.zone(), "Inventory at "),
      userTime(
        result.context.knownAt,
        o.zone(),
        " · known at ",
        ` · generation ${result.generation}.`,
      ),
    );
    renderAction();
    sync();
  }
  account.onchange = () => void o.act(readAccount);
  kind.onchange = () => {
    edited = true;
    renderAction();
    o.changed();
  };
  for (const n of [form, accountForm, destinationForm]) {
    n.oninput = n.onchange = () => {
      generation++;
      edited = true;
      o.changed();
    };
    n.onsubmit = (e) => e.preventDefault();
  }
  async function load() {
    if (forward) {
      forward.root.hidden = false;
      forward.load();
    }
    if (o.inventoryAvailable && !o.inventoryAvailable()) {
      directory = undefined;
      read = undefined;
      readOutput.replaceChildren();
      sync();
      return;
    }
    const header = o.context();
    workingDate.disabled = header.knowledgeMode === "retained";
    if (!dateInitialized || header.knowledgeMode === "retained") {
      workingDate.value = header.effectiveOn;
      dateInitialized = true;
    }
    const context = inventoryContext(),
      owner = o.identity(),
      token = ++generation,
      result = await o.api<Directory>("rec/directory", { context });
    if (
      token !== generation ||
      owner !== o.identity() ||
      JSON.stringify(context) !== JSON.stringify(inventoryContext())
    )
      return;
    if (!contextMatches(context, result.context))
      throw Error(
        "The inventory directory does not match this certified business date.",
      );
    directory = result;
    loadedContext = JSON.stringify(context);
    selectedDate = workingDate.value;
    read = undefined;
    readOutput.replaceChildren();
    choices(
      account,
      result.accounts.map((a) => ({
        value: a.id,
        label: `${a.registryAccountReference} · ${referenceName(result.registries.find((r) => samePins(r, a) && r.code === a.registryCode)?.label, a.registryCode)} · ${displayName(result.books.find((b) => b.id === a.bookId)?.name ?? "Authorized book")}`,
      })),
    );
    choices(
      configBook,
      result.books.map((b) => ({ value: b.id, label: displayName(b.name) })),
    );
    choices(
      configEntity,
      result.legalEntities.map((p) => ({
        value: JSON.stringify([p.id, p.revision]),
        label: `${displayName(p.name)} · revision ${p.revision}`,
      })),
    );
    choices(
      destinationParty,
      result.counterparties.map((p) => ({
        value: JSON.stringify([p.id, p.revision]),
        label: `${displayName(p.name)} · revision ${p.revision}`,
      })),
    );
    for (const n of [configRegistry, destinationRegistry])
      choices(
        n,
        result.registries.map((r) => ({
          value: pinKey(r),
          label: referenceName(r.label, r.code),
        })),
      );
    renderAction();
    status.replaceChildren(
      userTime(result.at, o.zone(), "Certificate accounts at "),
      userTime(result.context.knownAt, o.zone(), " · known at ", "."),
    );
    sync();
  }
  function sync() {
    forward?.sync();
    const available = !o.inventoryAvailable || o.inventoryAvailable();
    directoryCard.hidden = readCard.hidden = !available;
    host.inert = o.busy();
    const pending = !!bank().pending.command;
    let matched = false;
    try {
      matched =
        !!loadedContext && loadedContext === JSON.stringify(inventoryContext());
    } catch {
      /* The changed header or inventory date has not been read. */
    }
    record.disabled = !matched || !read?.canRecord || pending;
    accountSave.disabled = destinationSave.disabled =
      !matched || !directory?.canConfigure || pending;
    recovery.hidden = !pending;
    refresh.disabled = false;
    configure.hidden = !available || !directory?.canConfigure;
    evidenceCard.hidden = !available || !directory?.canRecord;
  }
  function clearInventory() {
    generation++;
    loadedContext = "";
    directory = undefined;
    read = undefined;
    edited = false;
    for (const n of [
      account,
      configBook,
      configEntity,
      configRegistry,
      destinationParty,
      destinationRegistry,
    ])
      n.replaceChildren();
    for (const n of [form, accountForm, destinationForm]) n.reset();
    Object.values(times).forEach((t) => t.clear());
    values.clear();
    actionFields.replaceChildren();
    readOutput.replaceChildren();
    status.textContent =
      "Read the explicit inventory business date and knowledge context.";
    sync();
  }
  function reset() {
    forward?.reset();
    dateInitialized = false;
    selectedDate = "";
    workingDate.value = "";
    clearInventory();
  }
  workingDate.oninput = () => {
    generation++;
    record.disabled = true;
    accountSave.disabled = destinationSave.disabled = true;
    status.textContent =
      "Read the changed working inventory date before using its accounts or recording evidence.";
  };
  workingDate.onchange = () => {
    if (
      edited &&
      !window.confirm(
        "Changing the inventory date discards unsaved evidence fields. Outstanding commands remain recoverable under their original date.",
      )
    ) {
      workingDate.value = selectedDate;
      status.textContent =
        "The displayed inventory and unsaved evidence fields keep their original business date.";
      sync();
      return;
    }
    const date = workingDate.value;
    clearInventory();
    workingDate.value = date;
    dateInitialized = true;
    o.changed();
  };
  let forward: ReturnType<typeof setupRecForward> | undefined;
  if (o.trading) {
    const forwardHost = card("REC trade entry");
    forward = setupRecForward(forwardHost, {
      ...o.trading,
      zone: o.zone,
      api: o.api,
      act: o.act,
      busy: o.busy,
      identity: o.identity,
      changed: o.changed,
    });
  }
  sync();
  return {
    load,
    reset,
    sync,
    forward,
    businessDate: () => directory?.context.effectiveOn ?? null,
    edited: () => edited || !!bank().pending.command || !!forward?.unsaved(),
    unsaved: () => edited || !!bank().pending.command || !!forward?.unsaved(),
    unconfirmed: () => !!bank().pending.command || !!forward?.unconfirmed(),
    selected: () => read?.account.id ?? null,
  };
}
