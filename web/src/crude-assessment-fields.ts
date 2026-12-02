import { displayName, friendly } from "./market-view.js";
import { paymentDateInput } from "./payment-date.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Source = {
  curve: string;
  contractId: string;
  seriesId: string;
  name: string;
  deliveryFrom: string;
  deliveryTo: string;
  source: string;
  role: string;
};
type Reference = {
  revision: { catalogId: string; revisionId: string };
  code: string;
};
export type CrudeAssessmentCatalog = {
  sources: Source[];
  clocks: { reference: Reference; name: string }[];
};

// Dates and source eligibility are resolved by the backend. The ticket only
// collects explicit selections, including an independent forecast for each day.
export function crudeAssessmentFields(o: {
  api: Api;
  act: (f: () => Promise<void>) => Promise<void>;
  changed: () => void;
  context: () => Record<string, unknown>;
  assignment: () =>
    { definitionRevisionId: string; crudeSetupId?: string | null } | undefined;
  calendar: () => unknown;
}) {
  const element = document.createElement("section");
  element.id = "crude-assessment-fields";
  element.hidden = true;
  element.innerHTML = `<h4>Monthly assessment</h4><div class="schedule-fields">
 <label>Pricing month · first date<input name="pricingMonth" type="date"></label><label>Publication clock<select name="clock"></select></label>
 <label>Publication time<input name="publicationTime" type="time" step="60"></label><label>Actual assessment source<select name="actual"></select></label>
 <label>Signed differential<input name="differential" inputmode="decimal"></label><label>Provisional price<input name="provisionalPrice" inputmode="decimal"></label>
 <label>Provisional due date<input name="provisionalDueAt" type="date"></label></div>
 <button type="button" data-action="dates">Load publication dates</button><p data-state role="status"></p>
 <div class="schedule-fields"><label>Forecast source for listed dates<select name="bulkForecast"></select></label><button type="button" data-action="apply">Apply selected forecast to listed dates</button></div>
 <div data-dates></div>`;
  const get = <T extends HTMLElement>(selector: string) =>
    element.querySelector<T>(selector)!;
  const field = (name: string) =>
    get<HTMLInputElement | HTMLSelectElement>(`[name="${name}"]`);
  const due = paymentDateInput(field("provisionalDueAt") as HTMLInputElement);
  let catalog: CrudeAssessmentCatalog | undefined,
    identity = "",
    generation = 0,
    dates: { day: string; fixingAt: string }[] = [],
    loadedKey = "";
  const source = (value: string) => {
    const found = catalog?.sources.find(
      (s) => JSON.stringify([s.curve, s.contractId, s.seriesId]) === value,
    );
    if (!found)
      throw Error("Choose an exact listed assessment or forecast source.");
    return {
      curve: found.curve,
      contractId: found.contractId,
      seriesId: found.seriesId,
    };
  };
  const clock = () => {
    const found = catalog?.clocks.find(
      (c) => JSON.stringify(c.reference) === field("clock").value,
    );
    if (!found) throw Error("Choose the publication clock.");
    return found.reference;
  };
  const dateRequest = () => {
    const a = o.assignment();
    if (!a) throw Error("Resolve the physical delivery references first.");
    return {
      context: o.context(),
      definitionRevisionId: a.definitionRevisionId,
      crudeSetupId: a.crudeSetupId ?? null,
      pricingMonth: field("pricingMonth").value,
      publicationClock: clock(),
      publicationTime: field("publicationTime").value,
      calendarPolicy: o.calendar(),
    };
  };
  const options = () =>
    catalog?.sources.map(
      (s) =>
        new Option(
          `${displayName(s.name)} · ${s.deliveryFrom} to ${s.deliveryTo} · ${friendly(s.source)} / ${friendly(s.role)}`,
          JSON.stringify([s.curve, s.contractId, s.seriesId]),
        ),
    ) ?? [];
  const fill = (select: HTMLSelectElement) =>
    select.replaceChildren(new Option("Choose…", ""), ...options());
  function clearDates() {
    generation++;
    dates = [];
    loadedKey = "";
    get("[data-dates]").replaceChildren();
    get("[data-state]").textContent =
      catalog && !catalog.clocks.length
        ? "Monthly assessment dates are unavailable: this reference revision has no published clock rules. Ask the workspace administrator to publish a complete reference revision, then resolve the delivery references again."
        : "Load the dates from the selected publication calendar, then choose each forecast source.";
  }
  get<HTMLButtonElement>("[data-action=dates]").onclick = () =>
    void o.act(async () => {
      clearDates();
      o.changed();
      const g = generation,
        request = dateRequest(),
        key = JSON.stringify(request);
      const result = await o.api<{
        observations: { day: string; fixingAt: string }[];
      }>("crude/assessment/dates", request);
      if (g !== generation || key !== JSON.stringify(dateRequest())) return;
      dates = result.observations;
      loadedKey = key;
      const host = get("[data-dates]");
      for (const day of dates) {
        const label = document.createElement("label");
        label.textContent = day.day + " · forecast source";
        const select = document.createElement("select");
        select.dataset.day = day.day;
        fill(select);
        label.append(select);
        host.append(label);
      }
      get("[data-state]").textContent =
        `${dates.length} publication dates. Every date requires an explicit forecast selection.`;
    });
  get<HTMLButtonElement>("[data-action=apply]").onclick = () => {
    source(field("bulkForecast").value);
    for (const select of element.querySelectorAll<HTMLSelectElement>(
      "select[data-day]",
    ))
      select.value = field("bulkForecast").value;
    o.changed();
  };
  element.addEventListener("change", (event) => {
    const name = (event.target as HTMLInputElement).name;
    if (["pricingMonth", "clock", "publicationTime"].includes(name))
      clearDates();
    o.changed();
  });
  return {
    element,
    setCatalog(next: CrudeAssessmentCatalog | undefined) {
      const key = JSON.stringify(next);
      if (key === identity) return;
      identity = key;
      catalog = next;
      clearDates();
      for (const name of ["actual", "bulkForecast"])
        fill(field(name) as HTMLSelectElement);
      (field("clock") as HTMLSelectElement).replaceChildren(
        new Option("Choose…", ""),
        ...(next?.clocks.map(
          (c) => new Option(displayName(c.name), JSON.stringify(c.reference)),
        ) ?? []),
      );
    },
    sync(active: boolean, locked: boolean) {
      element.hidden = !active;
      for (const f of element.querySelectorAll<
        HTMLInputElement | HTMLSelectElement
      >("input,select")) {
        f.disabled = locked || !active;
        f.required = active && f.name !== "bulkForecast";
      }
      for (const b of element.querySelectorAll<HTMLButtonElement>("button"))
        b.disabled = locked || !active || !catalog?.clocks.length;
    },
    reset() {
      catalog = undefined;
      identity = "";
      clearDates();
      for (const f of element.querySelectorAll<
        HTMLInputElement | HTMLSelectElement
      >("input,select"))
        f.value = "";
      due.clear();
    },
    async read() {
      if (!dates.length || loadedKey !== JSON.stringify(dateRequest()))
        throw Error(
          "Reload the current publication dates and review their forecast selections.",
        );
      return {
        pricingMonth: field("pricingMonth").value,
        publicationClock: clock(),
        publicationTime: field("publicationTime").value,
        assessment: source(field("actual").value),
        forecasts: dates.map((day) => ({
          day: day.day,
          source: source(
            get<HTMLSelectElement>(`select[data-day="${day.day}"]`).value,
          ),
        })),
        differential: field("differential").value,
        provisionalPrice: field("provisionalPrice").value,
        provisionalDueAt: await due.instant(),
      };
    },
  };
}
