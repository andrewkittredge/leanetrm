import { userZone } from "./user-time-display.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
export function localTimeValue(instant: string, zone: string, seconds = false) {
  const parts = new Intl.DateTimeFormat("en-CA", {
    timeZone: zone,
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
  }).formatToParts(new Date(instant));
  const part = (name: string) => parts.find((p) => p.type === name)!.value;
  return `${part("year").padStart(4, "0")}-${part("month")}-${part("day")}T${part("hour")}:${part("minute")}${seconds ? ":" + part("second") : ""}`;
}
// Formatting is presentation; the managed resolver determines actual instants.
export function zonedInput(
  input: HTMLInputElement,
  zone: () => string,
  api: Api,
) {
  input.dataset.userTimeInput = "";
  const offsets = document.createElement("select");
  offsets.hidden = true;
  offsets.setAttribute("aria-label", "Repeated local time · choose UTC offset");
  input.after(offsets);
  let exact: string | undefined,
    display = "",
    displayZone = zone(),
    choicesKey = "";
  function clearOffset() {
    offsets.replaceChildren();
    offsets.hidden = true;
    choicesKey = "";
  }
  input.addEventListener("input", () => {
    exact = undefined;
    clearOffset();
  });
  offsets.addEventListener("change", () => {
    exact = undefined;
  });
  function set(instant: string) {
    exact = instant;
    displayZone = zone();
    input.value = localTimeValue(instant, displayZone, input.step === "1");
    display = input.value;
    clearOffset();
  }
  function clear() {
    exact = undefined;
    input.value = "";
    display = "";
    displayZone = zone();
    clearOffset();
  }
  const control = {
    set,
    clear,
    resolved() {
      if (exact && input.value === display && displayZone === zone())
        return exact;
      throw Error("Resolve the current local time before using this request.");
    },
    refresh() {
      if (displayZone === zone()) return;
      if (exact) set(exact);
      else clear();
    },
    async instant() {
      if (exact && input.value === display && displayZone === zone())
        return exact;
      const local = input.value,
        selectedZone = zone(),
        key = JSON.stringify([local, selectedZone]);
      const result = await api<{
        candidates: { instant: string; offset: string }[];
      }>("time/inspect", { localTime: local, timeZone: selectedZone });
      if (input.value !== local || zone() !== selectedZone)
        throw Error(
          "The local time or display timezone changed. Resolve the current value again.",
        );
      const retain = (instant: string) => {
        exact = resolvedUtcInstant(instant);
        display = input.value;
        displayZone = selectedZone;
        return exact;
      };
      if (result.candidates.length === 1)
        return retain(result.candidates[0].instant);
      if (result.candidates.length !== 2)
        throw Error("This local time cannot be resolved.");
      if (choicesKey !== key) {
        choicesKey = key;
        offsets.replaceChildren(
          new Option("Clock repeats · choose an offset…", ""),
          ...result.candidates.map(
            (c) => new Option("UTC" + c.offset, c.instant),
          ),
        );
        offsets.hidden = false;
      }
      if (!result.candidates.some((c) => c.instant === offsets.value))
        throw Error(
          "That local time occurs twice. Choose its UTC offset before continuing.",
        );
      return retain(offsets.value);
    },
  };
  input.addEventListener("user-time-change", () => control.refresh());
  return control;
}

// Existing form labels own these controls. Local entry uses the same managed
// resolver as the header, including its explicit repeated-hour choice.
export function zonedField(
  input: HTMLInputElement,
  zone: () => string,
  api: Api,
) {
  input.type = "datetime-local";
  input.step = "1";
  input.before(" · ", userZone(zone()));
  return zonedInput(input, zone, api);
}

export function resolvedUtcInstant(value: string) {
  if (
    !/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(
      value,
    )
  )
    throw Error("Resolve the local time to an exact UTC instant first.");
  return value.replace(/\+00:00$/, "Z");
}
// Receipt identity compares native UTC text, preserving sub-millisecond digits.
// Display Date objects must never determine whether two retained clocks match.
export function utcInstantKey(value: string) {
  const text = resolvedUtcInstant(value),
    match = /^(.+T\d{2}:\d{2}:\d{2})(?:\.(\d{1,7}))?Z$/.exec(text)!;
  return match[1] + "." + (match[2] ?? "").padEnd(7, "0") + "Z";
}
export function sameUtcInstant(a: unknown, b: unknown): boolean {
  try {
    return (
      typeof a === "string" &&
      typeof b === "string" &&
      utcInstantKey(a) === utcInstantKey(b)
    );
  } catch {
    return false;
  }
}
