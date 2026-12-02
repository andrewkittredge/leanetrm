import {
  displayExactInstant,
  displayName,
  distinctChoices,
  friendly,
  referenceName,
} from "./market-view.js";
import { zonedInput } from "./user-time.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
type Choices = {
  sessions: { code: string; name: string }[];
  books: { id: string; name: string }[];
  futuresPolicies: {
    id: string;
    revision: number;
    mode: string;
    fromAt: string;
    untilAt: string;
  }[];
  canEnroll: boolean;
  canSweepOptions: boolean;
  canDeliverPhysically: boolean;
  actions: string[];
  discoveryPolicy: string;
  swapDuePolicy: string;
  knowledgePolicy: string;
  maximumPage: number;
  maximumTimeoutSeconds: number;
  maximumAttempts: number;
  minimumIntervalSeconds: number;
  maximumIntervalSeconds: number;
};
const element = <K extends keyof HTMLElementTagNameMap>(
  tag: K,
  text?: string,
) => {
  const n = document.createElement(tag);
  if (text !== undefined) n.textContent = text;
  return n;
};
export const SWEEP_ACTIONS: Record<string, string> = {
  "futures.margin": "Futures margin",
  "option.expiry": "Listed option expiry",
  "swap.determine": "Swap period determination",
};
export function closeSweepJobName(name: string) {
  const key = name.startsWith("Close sweep ")
    ? name.slice("Close sweep ".length)
    : "";
  const action = Object.hasOwn(SWEEP_ACTIONS, key)
    ? SWEEP_ACTIONS[key]
    : undefined;
  return action ? "Close sweep · " + action : displayName(name);
}

/** Selections only. The backend finds each close in force, assesses every occurrence and authorizes each child task. */
export function setupCloseSweep(
  host: HTMLElement,
  o: {
    api: Api;
    act: (work: () => Promise<void>) => Promise<void>;
    busy: () => boolean;
    identity: () => string;
    zone: () => string;
    pending: () => boolean;
    mutate: (path: string, body: Record<string, unknown>) => Promise<void>;
  },
) {
  const root = element("details");
  root.className = "card";
  root.append(element("summary", "Close lifecycle sweep"));
  root.append(
    element(
      "p",
      "Each close recorded for the chosen session dispatches the due lifecycle occurrences of the chosen books under each trade’s saved policy. Occurrences without configuration are reported, not defaulted.",
    ),
  );
  const form = element("form");
  form.className = "lifecycle-form";
  root.append(form);
  host.append(root);
  const fields = element("div");
  fields.className = "schedule-fields";
  form.append(fields);
  function field(key: string, label: string, type = "text") {
    const wrap = element("label", label),
      input = element("input");
    input.type = type;
    input.dataset.closeSweep = key;
    input.required = true;
    wrap.append(input);
    fields.append(wrap);
    return input;
  }
  function choice(key: string, label: string, multiple = false) {
    const wrap = element("label", label),
      select = element("select");
    select.dataset.closeSweep = key;
    select.required = true;
    select.multiple = multiple;
    wrap.append(select);
    fields.append(wrap);
    return select;
  }
  function options(
    select: HTMLSelectElement,
    values: [string, string, boolean?][],
  ) {
    const captions = distinctChoices(
      values.map(([value, label, disabled]) => ({ value, label, disabled })),
    );
    select.replaceChildren(
      ...(select.multiple ? [] : [new Option("Choose…", "")]),
      ...captions.map(({ value, label, disabled }) => {
        const option = new Option(label, value);
        option.disabled = !!disabled;
        return option;
      }),
    );
  }
  const load = element("button", "Load sessions, books and policies");
  load.type = "button";
  load.dataset.closeSweep = "choices";
  form.append(load);
  const name = field("name", "Job name");
  name.maxLength = 100;
  const session = choice("session", "Close session"),
    from = field("from", "First business day", "date"),
    to = field("to", "Window end (not included)", "date"),
    books = choice("books", "Books", true);
  const actionBox = element("fieldset");
  actionBox.append(element("legend", "Actions"));
  fields.append(actionBox);
  const actions = Object.fromEntries(
    Object.entries(SWEEP_ACTIONS).map(([code, label]) => {
      const wrap = element("label", label),
        box = element("input");
      box.type = "checkbox";
      box.dataset.closeSweep = code;
      wrap.prepend(box);
      actionBox.append(wrap);
      return [code, box];
    }),
  );
  const futuresPolicy = choice("futures-policy", "Futures margin policy"),
    swapDue = choice("swap-due", "Swap due policy"),
    physical = choice("physical", "Physically delivered occurrences");
  const discovery = choice("discovery", "Discovery"),
    knowledge = choice("knowledge", "Knowledge");
  const due = field("due", "First poll", "datetime-local"),
    expires = field("expires", "Stop polling at", "datetime-local");
  due.step = expires.step = "1";
  const dueTime = zonedInput(due, o.zone, o.api),
    expiryTime = zonedInput(expires, o.zone, o.api);
  const interval = field("interval", "Poll every (seconds)", "number"),
    pageSize = field("page-size", "Occurrences per page", "number"),
    dispatch = field("dispatch", "New child tasks per page", "number");
  const timeout = field(
      "timeout",
      "Page and child timeout (seconds)",
      "number",
    ),
    attempts = field("attempts", "Maximum attempts", "number");
  for (const input of [interval, pageSize, dispatch, timeout, attempts]) {
    input.step = "1";
    input.min = "1";
  }
  const note = element("p");
  form.append(note);
  const enroll = element("button", "Enroll sweep");
  enroll.type = "button";
  enroll.dataset.closeSweep = "enroll";
  form.append(enroll);
  const status = element("p");
  status.setAttribute("role", "status");
  root.append(status);
  let choices: Choices | undefined,
    generation = 0;
  form.onsubmit = (e) => e.preventDefault();
  form.addEventListener("change", () => sync());
  function selected() {
    return Object.entries(actions)
      .filter(([, box]) => box.checked)
      .map(([code]) => code);
  }
  function sync() {
    const blocked = o.busy() || o.pending();
    for (const input of form.querySelectorAll<
      HTMLInputElement | HTMLSelectElement | HTMLButtonElement
    >("input,select,button"))
      input.disabled = blocked;
    if (choices)
      actions["option.expiry"].disabled = blocked || !choices.canSweepOptions;
    futuresPolicy.required = actions["futures.margin"].checked;
    futuresPolicy.disabled = blocked || !actions["futures.margin"].checked;
    swapDue.required = actions["swap.determine"].checked;
    swapDue.disabled = blocked || !actions["swap.determine"].checked;
    enroll.disabled = blocked || !choices?.canEnroll || !selected().length;
    note.textContent = `Times display in ${o.zone()}. Closes are matched by their session business day; a replaced close is swept again without repeating processed occurrences.`;
  }
  load.onclick = () =>
    void o.act(async () => {
      const version = ++generation,
        actor = o.identity(),
        value = await o.api<Choices>("lifecycle/sweeps/choices");
      if (version !== generation || actor !== o.identity()) return;
      choices = value;
      options(
        session,
        value.sessions.map((s) => [s.code, referenceName(s.name, s.code)]),
      );
      options(
        books,
        value.books.map((b) => [b.id, displayName(b.name)]),
      );
      options(
        futuresPolicy,
        value.futuresPolicies.map((p) => [
          JSON.stringify([p.id, p.revision]),
          `${friendly(p.mode)} · Version ${p.revision} · ${displayExactInstant(p.fromAt, o.zone())} to ${displayExactInstant(p.untilAt, o.zone())}`,
        ]),
      );
      options(swapDue, [
        [
          value.swapDuePolicy,
          "Due once the close business day reaches the period end",
        ],
      ]);
      options(physical, [
        [
          "dispatch",
          "Dispatch them (needs gas holdings authority)",
          !value.canDeliverPhysically,
        ],
        ["exclude", "Report them without dispatching"],
      ]);
      options(discovery, [
        [
          value.discoveryPolicy,
          "Every close in force for the session, oldest first",
        ],
      ]);
      options(knowledge, [
        [value.knowledgePolicy, "Fresh cut when each child runs"],
      ]);
      interval.min = String(value.minimumIntervalSeconds);
      interval.max = String(value.maximumIntervalSeconds);
      pageSize.max = dispatch.max = String(value.maximumPage);
      timeout.max = String(value.maximumTimeoutSeconds);
      attempts.max = String(value.maximumAttempts);
      status.textContent = value.canEnroll
        ? "Choose every selection explicitly before enrolling."
        : "Enrolling a sweep requires job and trade amendment permissions.";
      sync();
    });
  enroll.onclick = () =>
    void o.act(async () => {
      const chosen = selected();
      if (
        !choices?.canEnroll ||
        !chosen.length ||
        !books.selectedOptions.length ||
        !form.reportValidity()
      )
        throw Error("Choose every selection and execution limit explicitly.");
      const version = generation,
        actor = o.identity(),
        dueAt = await dueTime.instant(),
        expiresAt = await expiryTime.instant();
      if (version !== generation || actor !== o.identity()) return;
      const [futuresPolicyId, futuresPolicyRevision] = chosen.includes(
        "futures.margin",
      )
        ? JSON.parse(futuresPolicy.value)
        : [null, null];
      await o.mutate("lifecycle/sweeps/enroll", {
        enrollmentId: crypto.randomUUID(),
        expectedRevision: 0,
        jobId: null,
        expectedJobVersion: null,
        source: {
          session: session.value,
          from: from.value,
          to: to.value,
          bookIds: [...books.selectedOptions].map((v) => v.value),
          actions: chosen,
          futuresPolicyId,
          futuresPolicyRevision,
          swapDuePolicy: chosen.includes("swap.determine")
            ? swapDue.value
            : null,
          physicalDelivery: physical.value === "dispatch",
          discoveryPolicy: discovery.value,
          knowledgePolicy: knowledge.value,
          pageLimit: Number(pageSize.value),
          dispatchLimit: Number(dispatch.value),
          childTimeoutSeconds: Number(timeout.value),
          childMaximumAttempts: Number(attempts.value),
        },
        schedule: {
          name: name.value,
          operation: "lifecycle_action_v1",
          dueAt,
          expiresAt,
          intervalSeconds: Number(interval.value),
          timeZone: "UTC",
          misfire: "run_once",
          overlap: "forbid",
          timeoutSeconds: Number(timeout.value),
          maximumAttempts: Number(attempts.value),
          profileId: null,
          profileVersion: null,
        },
      });
      status.textContent =
        "The sweep is enrolled. Use its job row to pause it or view swept closes.";
      sync();
    });
  sync();
  return {
    sync,
    refresh() {
      dueTime.refresh();
      expiryTime.refresh();
      sync();
    },
    reset() {
      generation++;
      choices = undefined;
      form.reset();
      dueTime.clear();
      expiryTime.clear();
      for (const select of [
        session,
        books,
        futuresPolicy,
        swapDue,
        physical,
        discovery,
        knowledge,
      ])
        options(select, []);
      status.textContent = "";
      sync();
    },
  };
}
