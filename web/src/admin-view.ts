import { renderRegularTable } from "./regular-table.js";
import {
  displayInstant,
  publicText,
  friendly,
  displayName,
} from "./market-view.js";
import { PendingCommand as PendingAdministration } from "./pending-command.js";
import {
  inForceRow,
  historyRow,
  type WorkspaceGrants,
} from "./agent-grants.js";
import type { RequestCommand as AdministrativeCommand } from "./pending-command.js";
import { accessChange, setupAccessLog, type Member } from "./access-log.js";
import { setupAccessReview } from "./access-review.js";
export { accessChange } from "./access-log.js";
export { PendingCommand as PendingAdministration } from "./pending-command.js";
export type { RequestCommand as AdministrativeCommand } from "./pending-command.js";

type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Audit = {
  operationId: string;
  at: string;
  actor: string;
  action: string;
  before: Member | null;
  after: Member;
};
// Every role and kind is listed so each account can be named; only assignable roles and creatable kinds are offered.
type Directory = {
  members: Member[];
  roles: {
    code: string;
    name: string;
    permissions: string[] | null;
    assignable: boolean;
  }[];
  audit: Audit[];
  kinds: { code: string; name: string; creatable: boolean }[];
  canCreate?: boolean;
};

export function knownAdministrationRejection(
  code: string | undefined,
): boolean {
  return (
    !!code &&
    [
      "admin_conflict",
      "admin_input",
      "last_administrator",
      "self_access_change",
      "admin_limit",
      "agent_managed",
      "access_denied",
      "request_format",
      "request_too_large",
      "request_token",
      "definition_rejected",
    ].includes(code)
  );
}
// The workspace's agent grants follow its members (docs/ai-assistant.md §7.1).
export function setupAdministration(
  run: (work: () => Promise<void>) => Promise<void>,
  api: Api,
  busy: () => boolean,
  zone: () => string,
  profile: () => string,
  updated: () => Promise<void>,
) {
  const get = <T extends HTMLElement = HTMLElement>(id: string) =>
    document.getElementById(id) as T;
  const field = (id: string) => get<HTMLInputElement | HTMLSelectElement>(id);
  const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string) => {
    const node = document.createElement(tag);
    if (text !== undefined) node.textContent = publicText(text);
    return node;
  };
  let directory: Directory | undefined,
    selected: Member | undefined,
    grants: WorkspaceGrants | undefined;
  const pending = new PendingAdministration(knownAdministrationRejection);
  const storageKey = () => `openetrm.admin.request.${profile()}`;
  const accessLog = setupAccessLog(run, api, busy, zone, profile);
  const accessReview = setupAccessReview(
    run,
    api,
    busy,
    zone,
    profile,
    () => directory?.members,
    { role: (code) => roleName(code), kind: (code) => kindName(code) },
    () => clearDirectory(),
  );
  function store() {
    try {
      if (pending.command)
        sessionStorage.setItem(storageKey(), JSON.stringify(pending.command));
      else sessionStorage.removeItem(storageKey());
    } catch {
      /* In-memory retry identity is still retained for this visit. */
    }
  }
  function pendingNote() {
    get("admin-pending").hidden = !pending.command;
  }
  function clearDirectory() {
    directory = undefined;
    selected = undefined;
    grants = undefined;
    get<HTMLFormElement>("admin-form").reset();
    get("admin-form").hidden = true;
    get("admin-new").hidden = true;
    for (const id of [
      "admin-members",
      "admin-audit",
      "admin-roles",
      "admin-role-permissions",
      "admin-grants",
      "admin-grant-history",
    ])
      get(id).replaceChildren();
    for (const id of ["admin-grants-card", "admin-grant-history-card"])
      get(id).hidden = true;
    accessLog.clear();
    accessReview.clear();
  }
  function fill(member?: Member) {
    selected = member;
    get<HTMLFormElement>("admin-form").reset();
    get("admin-form").hidden = directory?.canCreate === false && !member;
    field("admin-name").value = member?.name ?? "";
    field("admin-login").value = member?.login ?? "";
    field("admin-kind").value = member?.kind ?? "";
    get("admin-new-fields").hidden = !!member;
    get("admin-enabled-field").hidden = !member;
    get<HTMLInputElement>("admin-enabled").checked = member?.enabled ?? true;
    get("admin-form-title").textContent = member
      ? "Edit account"
      : "Create account";
    field("admin-login").required = !member;
    field("admin-kind").required = !member;
    for (const box of get("admin-roles").querySelectorAll<HTMLInputElement>(
      "input",
    ))
      box.checked = member?.roles.includes(box.value) ?? false;
  }
  // Role labels come from the directory; an unknown granted role is an inconsistency, not a guess.
  function kindName(code: string) {
    const kind = directory?.kinds.find((k) => k.code === code);
    if (!kind)
      throw Error("The account directory is inconsistent. Refresh accounts.");
    return kind.name;
  }
  function roleName(code: string) {
    const role = directory?.roles.find((r) => r.code === code);
    if (!role)
      throw Error("The account directory is inconsistent. Refresh accounts.");
    return role.name;
  }
  function button(label: string, work: () => void) {
    const b = el("button", label);
    b.type = "button";
    b.className = "secondary";
    b.onclick = () => {
      if (!busy()) work();
    };
    return b;
  }
  function render() {
    if (!directory) return;
    get("admin-new").hidden = directory.canCreate === false;
    const kind = field("admin-kind").value,
      first = el("option", "Choose a kind…");
    first.value = "";
    const kinds = directory.kinds.filter((k) => k.creatable);
    get("admin-kind").replaceChildren(
      first,
      ...kinds.map((k) => {
        const o = el("option", k.name);
        o.value = k.code;
        return o;
      }),
    );
    field("admin-kind").value = kinds.some((k) => k.code === kind) ? kind : "";
    // The native empty permission aggregate is null; it contributes no rows or grants to this comparison.
    const assignable = directory.roles
      .filter((role) => role.assignable)
      .map((role) => ({
        ...role,
        permissions: role.permissions === null ? [] : role.permissions,
      }));
    get("admin-roles").replaceChildren(
      ...assignable.map((role) => {
        const block = el("div"),
          label = el("label"),
          box = el("input");
        box.type = "checkbox";
        box.value = role.code;
        box.checked = selected?.roles.includes(role.code) ?? false;
        label.append(box, document.createTextNode(" " + role.name));
        block.className = "admin-role";
        block.append(label);
        return block;
      }),
    );
    // One row per permission any assignable role grants, one column per role: roles compare side by side. A permission is
    // named in words and keeps its exact code in its title.
    const permissions = [
      ...new Set(assignable.flatMap((role) => role.permissions)),
    ].sort((a, b) => friendly(a).localeCompare(friendly(b)));
    renderRegularTable(
      get("admin-role-permissions"),
      "admin-role-permissions",
      profile(),
      ["Permission", ...assignable.map((role) => role.name)],
      permissions.map((permission) => {
        const name = el("span", friendly(permission));
        name.title = permission;
        return [
          name,
          ...assignable.map((role) =>
            role.permissions.includes(permission) ? "Granted" : "",
          ),
        ];
      }),
      [],
      busy,
    );
    renderRegularTable(
      get("admin-members"),
      "admin-members",
      profile(),
      ["Name", "Kind", "Workspace access", "Roles", ""],
      directory.members.map((m) => [
        displayName(m.name),
        kindName(m.kind),
        m.enabled ? "Active" : "Suspended",
        m.roles.map(roleName).join(", ") || "No roles",
        m.kind === "agent"
          ? "Managed as an agent"
          : button("Edit", () => fill(m)),
      ]),
      [],
      busy,
    );
    renderRegularTable(
      get("admin-audit"),
      "admin-audit",
      profile(),
      ["Saved", "By", "Account", "Change"],
      directory.audit.map((a) => [
        displayInstant(a.at, zone()),
        a.actor,
        a.after.name,
        accessChange(a.before, a.after),
      ]),
      [],
      busy,
    );
    renderGrants();
    fill(selected && directory.members.find((m) => m.id === selected?.id));
    pendingNote();
  }
  // Read-only: each person grants and revokes their own.
  function renderGrants() {
    if (!grants) return;
    const shown = grants,
      instant = (at: string) => displayInstant(at, zone());
    renderRegularTable(
      get("admin-grants"),
      "admin-grants",
      profile(),
      ["Person", "Agent", "Model", "Reads", "Allowed", "Until"],
      shown.current.map((g) => inForceRow(g, shown.vendors, instant)),
      [],
      busy,
    );
    renderRegularTable(
      get("admin-grant-history"),
      "admin-grant-history",
      profile(),
      [
        "Recorded",
        "Person",
        "Agent",
        "Model",
        "Reads",
        "Until",
        "Change",
        "By",
      ],
      shown.history.map((r) => historyRow(r, shown.vendors, instant)),
      [],
      busy,
    );
    for (const id of ["admin-grants-card", "admin-grant-history-card"])
      get(id).hidden = false;
  }
  async function load() {
    // A denied reload must not leave a cached directory visible.
    const selectedId = selected?.id;
    clearDirectory();
    get("admin-pending").hidden = true;
    const read = await api<Directory>("admin");
    // Only the native null shape means an empty list. Refuse missing or malformed lists before exposing the directory.
    if (
      read.roles.some(
        (role) =>
          role.permissions !== null &&
          (!Array.isArray(role.permissions) ||
            !role.permissions.every(
              (permission) => typeof permission === "string",
            )),
      )
    )
      throw Error("The account directory is inconsistent. Refresh accounts.");
    directory = read;
    selected = directory.members.find((m) => m.id === selectedId);
    get("admin-form").hidden = false;
    try {
      const stored = sessionStorage.getItem(storageKey());
      pending.command = stored
        ? { ...JSON.parse(stored), uncertain: true }
        : undefined;
    } catch {
      pending.clear();
    }
    render();
    // The workspace's agent grants follow the directory; a refusal means access ended, so nothing read stays.
    try {
      grants = await api<WorkspaceGrants>("assistant/grants/workspace");
    } catch (error) {
      if ((error as { code?: string }).code === "access_denied")
        clearDirectory();
      throw error;
    }
    renderGrants();
    await accessReview.load();
  }
  async function send(command: AdministrativeCommand) {
    const owner = profile(),
      previouslyUncertain = pending.sending();
    store();
    let member: Member;
    try {
      member = await api<Member>(command.path, {
        ...command.body,
        operationId: command.operationId,
      });
      if (owner !== profile() || pending.command !== command) return;
    } catch (error) {
      if (owner !== profile() || pending.command !== command) return;
      const code = (error as { code?: string }).code;
      if (code === "access_denied") clearDirectory();
      pending.failed(code, previouslyUncertain);
      store();
      pendingNote();
      throw error;
    }
    pending.clear();
    store();
    selected = member;
    await updated();
    await load();
  }
  get<HTMLFormElement>("admin-form").onsubmit = (e) => {
    e.preventDefault();
    void run(async () => {
      if (pending.command)
        throw Error(
          "Reconcile the outstanding request before starting another account change.",
        );
      if (!directory)
        throw Error("Reload accounts to verify current administrative access.");
      const roles = [
        ...get("admin-roles").querySelectorAll<HTMLInputElement>(
          "input:checked",
        ),
      ]
        .map((n) => n.value)
        .sort();
      const body: Record<string, unknown> = selected
        ? {
            id: selected.id,
            expectedVersion: selected.version,
            name: field("admin-name").value,
            enabled: get<HTMLInputElement>("admin-enabled").checked,
            roles,
          }
        : {
            login: field("admin-login").value,
            name: field("admin-name").value,
            kind: field("admin-kind").value,
            roles,
          };
      const command = pending.begin(
        selected ? "admin/update" : "admin/create",
        body,
      );
      store();
      pendingNote();
      await send(command);
    });
  };
  get("admin-retry").onclick = () =>
    void run(async () => {
      if (pending.command) await send(pending.command);
    });
  get("admin-discard").onclick = () => {
    if (busy()) return;
    pending.clear();
    store();
    pendingNote();
  };
  get("admin-new").onclick = () => {
    if (!busy() && directory && !pending.command) fill();
  };
  get("admin-refresh").onclick = () => void run(load);
  return {
    load,
    unconfirmed: () => !!pending.command || accessReview.unconfirmed(),
    reset() {
      clearDirectory();
      pending.clear();
      accessReview.reset();
    },
    refresh() {
      render();
    },
  };
}
