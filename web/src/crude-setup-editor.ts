import { zonedInput } from "./user-time.js";
import { cloneRead } from "./read-references.js";
import {
  sideCalendar,
  referenceCalendarChoices,
  type SideCalendarCatalogRow,
} from "./side-calendar.js";
import { setupVersionLabels } from "./setup-versions.js";
import { crudeChoices, type CrudeReferenceData } from "./crude-selection.js";
import {
  referenceName,
  friendly,
  distinctChoices,
  type ClockRow,
} from "./market-view.js";
import {
  describeDeliveryField,
  selectOnlyDeliveryChoice,
} from "./delivery-setup-fields.js";
type Configuration = {
  code: string;
  deliveryReferenceCatalogId: string;
  deliveryReferenceRevisionId: string;
  commodity: string;
  grade: string;
  facility: string;
  custodyPoint: string;
  clock: string;
  definitionRevisionId: string;
  curve: string;
  validFrom: string;
  validTo: string;
  quantityPolicy: string;
};
type Version = {
  id: string;
  state: "draft" | "published";
  base_setup_id: string | null;
  publication_order: number | null;
  configuration: Configuration;
};
type Catalog = {
  sideCalendars: SideCalendarCatalogRow[];
  deliveryReferences: CrudeReferenceData;
  sources: {
    definitionRevisionId: string;
    curve: string;
    name: string;
    suggestedDeliveryPeriod?: { from: string; to: string } | null;
  }[];
  clocks: ClockRow[];
  quantityPolicies: { code: string; label: string }[];
  versions: Version[];
  proposals: Version[];
  contextSetups: Version[];
  proposal: Version | null;
  fieldDescriptions: Record<string, string>;
  canSave: boolean;
  canPublish: boolean;
};
type Pending = {
  path: string;
  body: Record<string, unknown>;
  uncertain: boolean;
};

export function setupCrudeConfiguration(o: {
  api: <T>(path: string, body?: unknown) => Promise<T>;
  act: (work: () => Promise<void>) => Promise<void>;
  busy: () => boolean;
  actor: () => string;
  historical: () => boolean;
  source: () => { snapshotId: string };
  marketLabel: () => string;
  zone: () => string;
}) {
  const root = document.getElementById("crude-setup-page")!;
  root.classList.add("delivery-setup");
  root.innerHTML = `<section class="card"><h2>Crude delivery setup</h2><p>Connect a grade, facility and custody point to an existing monthly assessment curve.</p>
 <div class="gas-setup-toolbar"><label>Delivery binding<select id="cs-binding"></select></label><input id="cs-version" type="hidden"><button id="cs-new" type="button" class="secondary">New binding</button><button id="cs-revise" type="button" class="secondary">Edit binding for this context</button></div><p class="field-help">Choose a published binding to inspect it, then edit a copy or create a new binding. Saved drafts are unpublished proposals. Save, check and publish are separate steps.</p>
 <div id="cs-proposals" class="field-help"></div><p id="cs-starting-values" class="field-help" hidden></p><form id="cs-fields" class="schedule-fields"><label>Binding code<input id="cs-code" required pattern="[a-z][a-z0-9_.-]{0,63}"></label><label>Commodity<select id="cs-commodity" required></select></label><label>Grade<select id="cs-grade" required></select></label><label>Facility<select id="cs-facility" required></select></label><label>Custody point<select id="cs-custodyPoint" required></select></label><label>Pricing source<select id="cs-source" required></select></label><label>Delivery clock<select id="cs-clock" required></select></label><label>Quantity relationship<select id="cs-policy" required></select></label><label>Valid from<input id="cs-from" type="date" required></label><label>Valid to · exclusive<input id="cs-to" type="date" required></label></form>
 <p id="cs-coverage" class="field-help"></p><p id="cs-version-state" role="status"></p><div class="schedule-actions"><button id="cs-save" type="button">Save draft</button><button id="cs-validate" type="button">Check saved draft</button><button id="cs-publish" type="button">Publish checked draft</button><button id="cs-retry" type="button" hidden>Retry original change</button></div><p id="cs-status" role="status"></p></section>
 <section class="card"><h3>Delivery value in this context</h3><p>Value an explicit delivery period and volume using the contextual published binding and the header’s prices. Delivery dates do not change the header’s As of or knowledge cutoff. The result is undiscounted; cash consideration and fees are separate obligations.</p><p id="cs-market"></p><div class="schedule-fields"><label>Delivery from · <span data-user-time-zone></span><input id="cs-preview-from" type="datetime-local" step="1"></label><label>Delivery to · exclusive · <span data-user-time-zone></span><input id="cs-preview-to" type="datetime-local" step="1"></label><label>Total standard volume<input id="cs-quantity" inputmode="decimal"></label></div><button id="cs-preview" type="button">Calculate delivery value</button><p id="cs-value" role="status"></p></section>`;
  const get = <T extends HTMLElement = HTMLElement>(id: string) =>
    document.getElementById(id) as T;
  const fromTime = zonedInput(
      get<HTMLInputElement>("cs-preview-from"),
      o.zone,
      o.api,
    ),
    toTime = zonedInput(get<HTMLInputElement>("cs-preview-to"), o.zone, o.api);
  root
    .querySelectorAll<HTMLElement>("[data-user-time-zone]")
    .forEach((node) => (node.textContent = o.zone()));
  const value = (id: string) =>
    get<HTMLInputElement | HTMLSelectElement>(id).value;
  const sourceKey = (p: { definitionRevisionId: string; curve: string }) =>
    JSON.stringify([p.definitionRevisionId, p.curve]);
  let catalog: Catalog | undefined,
    selected: Version | undefined,
    base: string | null = null,
    dirty = false,
    valid = false,
    newEntry = false,
    deliveryDatesTouched = false,
    epoch = 0,
    previewEpoch = 0,
    pending: Pending | undefined;
  const calendar = sideCalendar({
    zone: o.zone,
    id: "cs-calendar",
    choices: () => referenceCalendarChoices(catalog?.sideCalendars ?? []),
    purposes: () => ({ delivery: true, observation: false, payment: false }),
    changed: clearPreview,
  });
  get("cs-preview").before(calendar.element);
  function clearPreview() {
    previewEpoch++;
    get("cs-value").textContent = "";
  }
  const storageKey = () => `crude-setup-command:${o.actor()}`;
  function retain() {
    try {
      if (pending)
        sessionStorage.setItem(storageKey(), JSON.stringify(pending));
      else sessionStorage.removeItem(storageKey());
    } catch {
      /* The exact command remains in memory. */
    }
  }
  const definiteRefusals = new Set([
    "access_denied",
    "historical_read_only",
    "crude_setup_conflict",
    "crude_setup_input",
    "crude_setup_compatibility",
    "crude_setup_coverage",
    "crude_setup_market_scope",
    "request_invalid",
    "request_too_large",
  ]);
  function restore() {
    try {
      const p = JSON.parse(sessionStorage.getItem(storageKey()) ?? "null");
      if (
        ["crude-setup/save", "crude-setup/publish"].includes(p?.path) &&
        typeof p?.body?.operationId === "string"
      )
        pending = { path: p.path, body: p.body, uncertain: true };
    } catch {
      /* Stored transport state grants no authority. */
    }
  }
  function sync() {
    const readLocked = o.busy() || !!pending || !catalog,
      locked = readLocked || o.historical();
    for (const field of root.querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("input,select"))
      field.disabled = locked;
    for (const field of get("cs-fields").querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("input,select"))
      field.disabled =
        locked || !catalog?.canSave || selected?.state === "published";
    get<HTMLInputElement>("cs-code").disabled =
      locked || !catalog?.canSave || !!base || selected?.state === "published";
    get<HTMLButtonElement>("cs-save").disabled =
      locked || !catalog?.canSave || !dirty;
    get<HTMLButtonElement>("cs-validate").disabled =
      locked || selected?.state !== "draft" || dirty;
    get<HTMLButtonElement>("cs-publish").disabled =
      locked ||
      !catalog?.canPublish ||
      selected?.state !== "draft" ||
      dirty ||
      !valid;
    const previewLocked = readLocked || !o.source().snapshotId;
    for (const id of ["cs-preview-from", "cs-preview-to", "cs-quantity"])
      get<HTMLInputElement>(id).disabled = previewLocked;
    calendar.sync(previewLocked);
    get<HTMLButtonElement>("cs-preview").disabled =
      previewLocked || selected?.state !== "published" || dirty;
    get<HTMLSelectElement>("cs-binding").disabled = o.busy() || !!pending;
    get<HTMLButtonElement>("cs-new").disabled = locked || !catalog?.canSave;
    get<HTMLButtonElement>("cs-revise").disabled =
      locked || !catalog?.canSave || selected?.state !== "published";
    get("cs-retry").hidden = !pending;
    get<HTMLButtonElement>("cs-retry").disabled = o.busy() || o.historical();
  }
  function edited() {
    dirty = true;
    valid = false;
    clearPreview();
    get("cs-status").textContent = "Save and validate these changes.";
    sync();
  }
  function open(version?: Version, revise = false) {
    get<HTMLInputElement>("cs-version").value = version?.id ?? "";
    get<HTMLSelectElement>("cs-binding").value =
      version?.state === "published" ? version.configuration.code : "";
    selected = revise ? undefined : version;
    base = revise ? version!.id : (version?.base_setup_id ?? null);
    dirty = revise;
    valid = false;
    const c = version?.configuration;
    const sameReferences =
      !c ||
      (c.deliveryReferenceCatalogId === catalog?.deliveryReferences.catalogId &&
        c.deliveryReferenceRevisionId ===
          catalog?.deliveryReferences.revisionId);
    get<HTMLInputElement>("cs-code").value = c?.code ?? "";
    for (const key of [
      "commodity",
      "grade",
      "facility",
      "custodyPoint",
    ] as const)
      get<HTMLSelectElement>("cs-" + key).value = sameReferences
        ? (c?.[key] ?? "")
        : "";
    get<HTMLSelectElement>("cs-source").value = c ? sourceKey(c) : "";
    for (const [id, key] of [
      ["cs-clock", "clock"],
      ["cs-policy", "quantityPolicy"],
      ["cs-from", "validFrom"],
      ["cs-to", "validTo"],
    ] as const)
      get<HTMLInputElement | HTMLSelectElement>(id).value = c?.[key] ?? "";
    if (!sameReferences) get<HTMLSelectElement>("cs-clock").value = "";
    newEntry = !version;
    deliveryDatesTouched = false;
    get("cs-starting-values").hidden =
      !newEntry || !catalog?.canSave || o.historical();
    if (newEntry && catalog?.canSave && !o.historical()) {
      for (const select of get("cs-fields").querySelectorAll("select"))
        selectOnlyDeliveryChoice(select);
      suggestPeriod();
      get("cs-starting-values").textContent =
        "Starting values are editable: sole available choices are selected. When the pricing source has one future monthly period, its dates are filled. Enter a binding code and review the terms before saving.";
    }
    const visible = catalog?.versions ?? [],
      labels = setupVersionLabels(
        version && !visible.some((v) => v.id === version.id)
          ? [...visible, version]
          : visible,
      );
    get("cs-version-state").textContent = version
      ? `${revise ? "Revision of " : ""}${labels.get(version.id) ?? "a saved setup not listed here"}`
      : "New binding · review starting values and complete the remaining terms.";
    get("cs-status").textContent = sameReferences
      ? ""
      : `This setup was saved against an earlier delivery reference revision (${friendly(c!.commodity)}, ${friendly(c!.grade)}, ${friendly(c!.facility)}, ${friendly(c!.custodyPoint)}, ${friendly(c!.clock)}). Revising it into the current masters requires choosing each physical field again.`;
    clearPreview();
    sync();
  }
  function suggestPeriod() {
    const period = catalog?.sources.find(
      (s) => sourceKey(s) === value("cs-source"),
    )?.suggestedDeliveryPeriod;
    if (
      period &&
      !deliveryDatesTouched &&
      !value("cs-from") &&
      !value("cs-to")
    ) {
      get<HTMLInputElement>("cs-from").value = period.from;
      get<HTMLInputElement>("cs-to").value = period.to;
    }
  }
  async function refresh(id?: string) {
    const { snapshotId } = o.source();
    if (!snapshotId) {
      get("cs-status").textContent =
        "Select and apply a market close in the header to inspect delivery setup.";
      sync();
      return;
    }
    const query = new URLSearchParams({ snapshotId });
    if (id) query.set("proposalId", id);
    const e = epoch,
      actor = o.actor(),
      c = await o.api<Catalog>(
        "crude-setup/catalog" + (query.size ? "?" + query : ""),
      );
    if (e !== epoch || actor !== o.actor()) return;
    catalog = c;
    get<HTMLSelectElement>("cs-binding").replaceChildren(
      new Option("Choose a binding…", ""),
      ...distinctChoices(
        c.contextSetups.map((v) => ({
          value: v.configuration.code,
          label: friendly(v.configuration.code),
        })),
      ).map((v) => new Option(v.label, v.value)),
    );
    const proposals = c.proposals.filter(
        (v) => v.state === "draft" && eligible(v),
      ),
      proposalLabels = new Map(
        distinctChoices(
          proposals.map((v) => ({
            value: v.id,
            label: friendly(v.configuration.code),
          })),
        ).map((v) => [v.value, v.label]),
      );
    get("cs-proposals").replaceChildren();
    for (const v of proposals) {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "text-button";
      button.textContent = "Review proposal · " + proposalLabels.get(v.id);
      button.dataset.crudeDraft = v.id;
      button.onclick = () =>
        void leave().then((go) => {
          if (go) open(v);
        });
      get("cs-proposals").append(button);
    }
    const physicalChoices = crudeChoices(c.deliveryReferences, c.clocks);
    for (const key of [
      "commodity",
      "grade",
      "facility",
      "custodyPoint",
    ] as const)
      get<HTMLSelectElement>("cs-" + key).replaceChildren(
        new Option("Choose…", ""),
        ...physicalChoices[key].map((r) => new Option(r.label, r.value)),
      );
    get<HTMLSelectElement>("cs-source").replaceChildren(
      new Option("Choose existing pricing source…", ""),
      ...distinctChoices(
        c.sources.map((s) => ({
          value: sourceKey(s),
          label: referenceName(s.name, s.curve),
        })),
      ).map((s) => new Option(s.label, s.value)),
    );
    get<HTMLSelectElement>("cs-clock").replaceChildren(
      new Option("Choose delivery clock…", ""),
      ...physicalChoices.clock.map((k) => new Option(k.label, k.value)),
    );
    get<HTMLSelectElement>("cs-policy").replaceChildren(
      new Option("Choose quantity relationship…", ""),
      ...c.quantityPolicies.map((p) => new Option(p.label, p.code)),
    );
    get("cs-coverage").textContent =
      "Choose each physical reference separately. Saving validates the maintained delivery relationship; publication configures the pricing source for new trades.";
    get("cs-market").textContent = o.marketLabel();
    for (const input of root.querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("label input[id],label select[id]"))
      describeDeliveryField(input, c.fieldDescriptions?.[input.id.slice(3)]);
    const v = id && c.proposal?.id === id ? c.proposal : undefined;
    open(
      v && eligible(v)
        ? v
        : v
          ? c.contextSetups.find(
              (h) => h.configuration.code === v.configuration.code,
            )
          : c.contextSetups.length === 1
            ? c.contextSetups[0]
            : undefined,
    );
  }
  function eligible(v: Version) {
    const head = catalog?.contextSetups.find(
      (h) => h.configuration.code === v.configuration.code,
    );
    return v.state === "published"
      ? v.id === head?.id
      : v.base_setup_id === (head?.id ?? null);
  }
  function configuration(): Configuration {
    if (!get<HTMLFormElement>("cs-fields").reportValidity())
      throw Error("Complete every delivery and pricing term.");
    const refs = catalog?.deliveryReferences,
      s = catalog?.sources.find((s) => sourceKey(s) === value("cs-source"));
    if (!refs || !s)
      throw Error(
        "Choose visible physical references and the configuration pricing source.",
      );
    return {
      code: value("cs-code"),
      deliveryReferenceCatalogId: refs.catalogId,
      deliveryReferenceRevisionId: refs.revisionId,
      commodity: value("cs-commodity"),
      grade: value("cs-grade"),
      facility: value("cs-facility"),
      custodyPoint: value("cs-custodyPoint"),
      clock: value("cs-clock"),
      definitionRevisionId: s.definitionRevisionId,
      curve: s.curve,
      validFrom: value("cs-from"),
      validTo: value("cs-to"),
      quantityPolicy: value("cs-policy"),
    };
  }
  async function send() {
    if (!pending) return;
    const command = pending,
      e = epoch,
      actor = o.actor(),
      uncertain = command.uncertain;
    command.uncertain = true;
    retain();
    try {
      const result = await o.api<{
        setupId: string;
        state: string;
        operationId: string;
      }>(command.path, command.body);
      if (
        result.operationId !== command.body.operationId ||
        typeof result.setupId !== "string" ||
        !/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(result.setupId) ||
        !["draft", "published"].includes(result.state) ||
        (command.path === "crude-setup/publish" &&
          (result.setupId !== command.body.setupId ||
            result.state !== "published"))
      )
        throw Error(
          "The original response is unconfirmed. Retry the original change.",
        );
      if (e !== epoch || actor !== o.actor()) return;
      pending = undefined;
      retain();
      dirty = false;
      await refresh(result.setupId);
      if (e === epoch && actor === o.actor())
        get("cs-status").textContent =
          selected?.id !== result.setupId
            ? `Original change confirmed (${result.setupId}). Its outcome is outside this context; showing the binding resolved by the header. Start new changes explicitly from this context.`
            : result.state === "published"
              ? "Published version confirmed. New tickets derive pricing from the physical parameters; saved trades retain their selected version."
              : "Draft saved. Check this exact version before publication.";
    } catch (error) {
      if (
        e === epoch &&
        actor === o.actor() &&
        !uncertain &&
        definiteRefusals.has((error as { code?: string }).code ?? "")
      ) {
        pending = undefined;
        retain();
      }
      throw error;
    } finally {
      sync();
    }
  }
  async function mutate(path: string, body: Record<string, unknown>) {
    if (pending) throw Error("Retry the original change first.");
    pending = {
      path,
      body: cloneRead({ ...body, operationId: crypto.randomUUID() }),
      uncertain: false,
    };
    retain();
    await send();
  }
  function reset() {
    get("cs-starting-values").hidden = true;
    newEntry = false;
    deliveryDatesTouched = false;
    epoch++;
    previewEpoch++;
    catalog = undefined;
    calendar.reset();
    selected = undefined;
    pending = undefined;
    dirty = false;
    valid = false;
    base = null;
    restore();
    for (const input of root.querySelectorAll<
      HTMLInputElement | HTMLSelectElement
    >("input,select")) {
      input.value = "";
      if (input instanceof HTMLSelectElement) input.replaceChildren();
    }
    for (const id of [
      "cs-proposals",
      "cs-coverage",
      "cs-version-state",
      "cs-market",
      "cs-value",
    ])
      get(id).replaceChildren();
    get("cs-status").textContent = pending
      ? "A previous change awaits confirmation. Retry its original request."
      : "";
    sync();
  }
  async function load() {
    reset();
    await refresh();
  }
  for (const input of get("cs-fields").querySelectorAll("input,select"))
    input.addEventListener("input", edited);
  for (const id of ["cs-from", "cs-to"])
    get(id).addEventListener("input", () => {
      deliveryDatesTouched = true;
    });
  get("cs-source").addEventListener("input", () => {
    if (newEntry) suggestPeriod();
  });
  get("cs-binding").onchange = () =>
    void leave().then((go) => {
      if (go)
        open(
          catalog?.contextSetups.find(
            (v) => v.configuration.code === value("cs-binding"),
          ),
        );
      else
        get<HTMLSelectElement>("cs-binding").value =
          selected?.configuration.code ?? "";
    });
  get("cs-new").onclick = () =>
    void leave().then((go) => {
      if (go) open();
    });
  get("cs-revise").onclick = () =>
    void leave().then((go) => {
      if (go && selected?.state === "published") open(selected, true);
    });
  get("cs-save").onclick = () =>
    void o.act(() =>
      mutate("crude-setup/save", {
        baseSetupId: base,
        configuration: configuration(),
      }),
    );
  get("cs-retry").onclick = () => void o.act(send);
  get("cs-validate").onclick = () =>
    void o.act(async () => {
      const id = selected?.id,
        e = epoch,
        actor = o.actor();
      if (!id || dirty) throw Error("Save this version first.");
      valid = false;
      const result = await o.api<{ valid: boolean }>("crude-setup/validate", {
        setupId: id,
      });
      if (e !== epoch || actor !== o.actor() || selected?.id !== id) return;
      valid = result.valid;
      get("cs-status").textContent = result.valid
        ? "Delivery relationships, quantity equivalence and monthly source coverage are valid. Prices are checked at preview time."
        : "Correct the setup before publication.";
      sync();
    });
  get("cs-publish").onclick = () =>
    void o.act(async () => {
      if (!selected || !valid || dirty)
        throw Error("Validate this exact saved version first.");
      await mutate("crude-setup/publish", { setupId: selected.id });
    });
  get("cs-preview").onclick = () =>
    void o.act(async () => {
      const id = selected?.id,
        e = epoch,
        actor = o.actor();
      if (!id || dirty) throw Error("Choose a published binding.");
      const from = value("cs-preview-from"),
        to = value("cs-preview-to"),
        quantity = value("cs-quantity");
      if (!from || !to || !quantity)
        throw Error("Choose delivery instants and total standard volume.");
      const version = previewEpoch,
        calendarPolicy = calendar.read();
      const deliveryFrom = await fromTime.instant(),
        deliveryTo = await toTime.instant();
      if (
        e !== epoch ||
        version !== previewEpoch ||
        actor !== o.actor() ||
        selected?.id !== id
      )
        return;
      const result = await o.api<{
        presentValue: string;
        currency: { code: string };
        curve: string;
      }>("crude-setup/preview", {
        ...o.source(),
        setupId: id,
        knowledgeMode: "context",
        deliveryFrom,
        deliveryTo,
        quantity,
        calendarPolicy,
      });
      if (
        e === epoch &&
        version === previewEpoch &&
        actor === o.actor() &&
        selected?.id === id
      )
        get("cs-value").textContent =
          `Delivery value: ${result.presentValue} ${result.currency.code} · ${friendly(result.curve)}`;
    });
  for (const id of ["cs-preview-from", "cs-preview-to", "cs-quantity"])
    get(id).oninput = () => {
      clearPreview();
    };
  const dialog = document.createElement("dialog");
  dialog.id = "cs-leave";
  dialog.innerHTML =
    '<p>Discard unsaved crude setup changes?</p><div class="schedule-actions"><button type="button" id="cs-keep">Keep editing</button><button type="button" id="cs-discard">Discard changes</button></div>';
  root.append(dialog);
  let leaving: ((go: boolean) => void) | undefined;
  function finish(go: boolean) {
    if (go) dirty = false;
    dialog.close();
    const done = leaving;
    leaving = undefined;
    done?.(go);
  }
  get("cs-keep").onclick = () => finish(false);
  get("cs-discard").onclick = () => finish(true);
  dialog.oncancel = (e) => {
    e.preventDefault();
    finish(false);
  };
  function leave(): Promise<boolean> {
    if (!dirty) return Promise.resolve(true);
    if (leaving) return Promise.resolve(false);
    dialog.showModal();
    return new Promise((resolve) => {
      leaving = resolve;
    });
  }
  return { load, reset, sync, leave, unsaved: () => dirty || !!pending };
}
