import { renderRegularTable } from "./regular-table.js";
import { displayInstant, publicText } from "./market-view.js";
import { guardedCsv, downloadCsv } from "./csv-export.js";
import { zoneChoices } from "./preferences.js";

// The workspace's access log (D504): sign-in events of its members, administrative account changes and the log's own
// reads, read from the server a page at a time for the days chosen in a named time zone.
export type Member = {
  id: string;
  login: string;
  name: string;
  kind: string;
  enabled: boolean;
  version: number;
  roles: string[];
};
export type AccessLogEntry = {
  at: string;
  source: "sign_in" | "access_change" | "log_read";
  entry: string;
  action: string;
  accepted: boolean;
  person: string;
  login: string;
  actor: string | null;
  before: Member | null;
  after: Member | null;
  period: { zone: string; from: string; to: string } | null;
};
type Cursor = { at: string; source: string; entry: string };
export type AccessLogPage = {
  zone: string;
  from: string;
  to: string;
  utcFrom: string;
  utcTo: string;
  entries: AccessLogEntry[];
  next: Cursor | null;
};
type Api = <T>(path: string, body?: unknown) => Promise<T>;

export function accessChange(before: Member | null, after: Member): string {
  if (!before) return "Account created";
  const changes = [];
  if (before.name !== after.name) changes.push("Name changed");
  if (before.enabled !== after.enabled)
    changes.push(after.enabled ? "Access restored" : "Access suspended");
  if (JSON.stringify(before.roles) !== JSON.stringify(after.roles))
    changes.push("Roles changed");
  return changes.join(" · ") || "Details saved";
}
const signIns: Record<string, string> = {
  claim: "Invitation claimed",
  reset: "Password reset",
  login: "Signed in with password",
  logout: "Signed out",
  disabled: "Access suspended and sessions ended",
};
// An event the page does not know is named by its code rather than guessed.
export function accessLogEvent(entry: AccessLogEntry): string {
  if (entry.source === "access_change")
    return entry.after ? accessChange(entry.before, entry.after) : entry.action;
  if (entry.source === "log_read")
    return entry.period
      ? `Read the access log from ${entry.period.from} until ${entry.period.to} (${entry.period.zone})`
      : entry.action;
  return signIns[entry.action] ?? entry.action;
}
const headers = ["When", "Person", "Login", "Event", "Outcome", "By"];
export function accessLogRows(
  entries: AccessLogEntry[],
  zone: string,
): string[][] {
  return entries.map((e) => [
    displayInstant(e.at, zone, true),
    e.person,
    e.login,
    accessLogEvent(e),
    e.accepted ? "Accepted" : "Refused",
    e.actor ?? "",
  ]);
}
// A suspension's "By" is empty: the account change that ended its sessions names who made it.
// The period and its exact UTC bounds head the file; each entry keeps its exact UTC instant and its source's identity.
export function accessLogCsv(
  page: Pick<AccessLogPage, "zone" | "from" | "to" | "utcFrom" | "utcTo">,
  entries: AccessLogEntry[],
  lastDay: string,
): string {
  return (
    guardedCsv([
      ["Access log"],
      ["Time zone", page.zone],
      ["First day", page.from],
      ["Last day", lastDay],
      ["UTC from", page.utcFrom],
      ["UTC until", page.utcTo],
      [],
    ]) +
    guardedCsv([
      [
        "UTC instant",
        "Source",
        "Entry",
        "Person",
        "Login",
        "Event code",
        "Event",
        "Outcome",
        "By",
      ],
      ...entries.map((e) => [
        e.at,
        e.source,
        e.entry,
        e.person,
        e.login,
        e.action,
        accessLogEvent(e),
        e.accepted ? "Accepted" : "Refused",
        e.actor ?? "",
      ]),
    ])
  );
}
// The day after an entered last day, which the period ends before.
export function dayAfter(day: string): string {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(day)) throw Error("Enter the last day.");
  const next = new Date(day + "T00:00:00Z");
  next.setUTCDate(next.getUTCDate() + 1);
  return next.toISOString().slice(0, 10);
}
function path(zone: string, from: string, to: string, after: Cursor | null) {
  const query = new URLSearchParams({ zone, from, to });
  if (after) {
    query.set("afterAt", after.at);
    query.set("afterSource", after.source);
    query.set("afterEntry", after.entry);
  }
  return "admin/audit?" + query.toString();
}

export function setupAccessLog(
  run: (work: () => Promise<void>) => Promise<void>,
  api: Api,
  busy: () => boolean,
  zone: () => string,
  profile: () => string,
) {
  const get = <T extends HTMLElement = HTMLElement>(id: string) =>
    document.getElementById(id) as T;
  let shown:
    | { page: AccessLogPage; entries: AccessLogEntry[]; lastDay: string }
    | undefined;
  function period() {
    const zoneValue = get<HTMLSelectElement>("admin-log-zone").value,
      from = get<HTMLInputElement>("admin-log-from").value,
      last = get<HTMLInputElement>("admin-log-to").value;
    if (!zoneValue) throw Error("Choose a time zone.");
    if (!from) throw Error("Enter the first day.");
    if (!last) throw Error("Enter the last day.");
    if (last < from) throw Error("The last day cannot precede the first.");
    return { zone: zoneValue, from, to: dayAfter(last), lastDay: last };
  }
  function render() {
    get("admin-log-more").hidden = !shown?.page.next;
    if (!shown) {
      get("admin-log").replaceChildren();
      return;
    }
    renderRegularTable(
      get("admin-log"),
      "admin-log",
      profile(),
      headers,
      accessLogRows(shown.entries, shown.page.zone),
      [],
      busy,
    );
    get("admin-log-summary").textContent = publicText(
      `${shown.entries.length} ${shown.entries.length === 1 ? "entry" : "entries"} shown` +
        (shown.page.next ? "; more remain." : "."),
    );
  }
  async function read() {
    const chosen = period();
    shown = undefined;
    render();
    const page = await api<AccessLogPage>(
      path(chosen.zone, chosen.from, chosen.to, null),
    );
    shown = { page, entries: page.entries, lastDay: chosen.lastDay };
    render();
  }
  async function more() {
    if (!shown?.page.next) return;
    const { page: previous, lastDay } = shown;
    const page = await api<AccessLogPage>(
      path(previous.zone, previous.from, previous.to, previous.next),
    );
    if (shown?.page !== previous) return;
    shown = { page, entries: [...shown.entries, ...page.entries], lastDay };
    render();
  }
  // Export reads every remaining page of the shown period, so the file holds the whole period.
  async function exportAll() {
    if (!shown) await read();
    while (shown?.page.next) await more();
    if (shown)
      downloadCsv(
        "leanetrm-access-log.csv",
        accessLogCsv(shown.page, shown.entries, shown.lastDay),
      );
  }
  const zones = get<HTMLSelectElement>("admin-log-zone");
  zones.replaceChildren(
    ...zoneChoices(zone()).map((choice) => {
      const o = document.createElement("option");
      o.value = choice.value;
      o.textContent = choice.name;
      return o;
    }),
  );
  zones.value = zone();
  // A changed period no longer describes what is shown.
  for (const id of ["admin-log-zone", "admin-log-from", "admin-log-to"])
    get(id).addEventListener("change", () => {
      shown = undefined;
      render();
      get("admin-log-summary").textContent = "";
    });
  get<HTMLFormElement>("admin-log-form").onsubmit = (e) => {
    e.preventDefault();
    if (!busy()) void run(read);
  };
  get("admin-log-more").onclick = () => {
    if (!busy()) void run(more);
  };
  get("admin-log-export").onclick = () => {
    if (!busy()) void run(exportAll);
  };
  return {
    clear() {
      shown = undefined;
      render();
      get("admin-log-summary").textContent = "";
    },
  };
}
