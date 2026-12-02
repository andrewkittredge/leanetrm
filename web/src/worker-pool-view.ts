import { friendly } from "./market-view.js";
import { renderRegularTable } from "./regular-table.js";
import { infrastructureStatus } from "./infrastructure-view.js";

type Workload = {
  jobId: string;
  kind: string;
  attempt: number;
  startedAt: string | null;
  scenarioCount: number | null;
  shocks: number | null;
  run: { part: number; parts: number } | null;
  selectedTradeCount: number | null;
  bookCount: number;
  booksTruncated: boolean;
  books: { id: string; name: string }[];
};
type WorkerTask = {
  id: string;
  node: string;
  engine: string | null;
  seen: string | null;
  state: string;
  workload?: Workload | null;
};
export type WorkerPool = {
  clusterId: string;
  maximum: number;
  desired: number;
  observed: number | null;
  observedAt: string | null;
  generation: number;
  diagnostic: string | null;
  canScale: boolean;
  tasks: WorkerTask[];
};
type LogEntry = { id: number; source: string; message: string; at: string };
type Options = {
  identity: () => string;
  instant: (at: string) => string;
  busy: () => boolean;
  act: (work: () => Promise<void>) => Promise<void>;
  api: <T>(path: string) => Promise<T>;
  scale: (pool: WorkerPool, replicas: number) => Promise<void>;
};

function workloadName(work: Workload) {
  return (
    (
      {
        sensitivities: "Delta / sensitivity ladder",
        monte_carlo: "Monte Carlo VaR / ES",
        hybrid_monte_carlo: "Hybrid Monte Carlo VaR / ES",
        historical: "Historical VaR / ES",
        parametric: "Parametric VaR / ES",
        economic_lifecycle: "Economic lifecycle VaR / ES",
        scenarios: "Joint scenarios",
        derivatives: "Joint derivatives",
      } as Record<string, string>
    )[work.kind] ?? "Risk calculation"
  );
}
function requestedWork(work: Workload) {
  const parts = work.run ? `Part ${work.run.part} of ${work.run.parts} · ` : "";
  if (work.shocks !== null)
    return parts + work.shocks.toLocaleString() + " requested factor bumps";
  if (work.scenarioCount !== null)
    return (
      parts +
      work.scenarioCount.toLocaleString() +
      (work.kind.includes("monte_carlo")
        ? " requested paths"
        : " requested scenarios")
    );
  return parts + "Retained request";
}

export function setupWorkerPool(options: Options) {
  const panel = document.getElementById("jobs-worker-pool")!;
  const log = document.getElementById("jobs-infra-log")!;
  let generation = 0,
    panelVersion = 0,
    timer: ReturnType<typeof setTimeout> | undefined;
  let selectedTask: string | null = null;
  function cancelPoll() {
    panelVersion++;
    clearTimeout(timer);
  }
  async function refresh(version: number) {
    if (
      version !== panelVersion ||
      document.getElementById("jobs-page")?.hidden
    )
      return;
    if (options.busy()) {
      timer = setTimeout(() => void refresh(version), 5000);
      return;
    }
    const identity = options.identity();
    try {
      const value = await options.api<{
        pool: WorkerPool | null;
        canReadLogs: boolean;
      }>("infrastructure/pool");
      if (version !== panelVersion || identity !== options.identity()) return;
      show(value.pool, value.canReadLogs);
    } catch {
      if (version !== panelVersion || identity !== options.identity()) return;
      clear();
      append(panel, "p", "Worker status unavailable. Refresh Jobs to retry.");
    }
  }
  function closeConsole() {
    generation++;
    log.replaceChildren();
    log.hidden = true;
  }
  function clear() {
    cancelPoll();
    closeConsole();
    selectedTask = null;
    panel.replaceChildren();
  }
  function append<K extends keyof HTMLElementTagNameMap>(
    parent: HTMLElement,
    tag: K,
    value?: string,
  ) {
    const element = document.createElement(tag);
    if (value !== undefined) element.textContent = value;
    parent.append(element);
    return element;
  }
  function button(
    parent: HTMLElement,
    label: string,
    action: () => Promise<void>,
  ) {
    const element = append(parent, "button", label);
    element.type = "button";
    element.className = "secondary";
    element.onclick = () => {
      if (!options.busy()) void options.act(action);
    };
    return element;
  }
  async function logs(stream: "worker" | "node") {
    const version = ++generation,
      identity = options.identity();
    log.replaceChildren();
    log.hidden = false;
    log.className = "infra-console";
    const header = append(log, "div");
    header.className = "card-heading";
    append(
      header,
      "h4",
      stream === "worker" ? "Worker application log" : "Server events",
    );
    const controls = append(header, "div");
    controls.className = "infra-actions";
    const reload = button(controls, "Refresh logs", () => logs(stream));
    reload.disabled = true;
    const close = append(controls, "button", "Close console");
    close.type = "button";
    close.className = "secondary";
    close.onclick = closeConsole;
    const status = append(log, "p", "Loading logs…");
    status.className = "field-help";
    status.setAttribute("role", "status");
    const rows = append(log, "div");
    rows.className = "infra-console-rows";
    const detail = append(log, "pre");
    detail.className = "infra-log-detail";
    detail.hidden = true;
    try {
      const entries = await options.api<LogEntry[]>(
        "infrastructure/logs/" + stream,
      );
      if (generation !== version || identity !== options.identity()) return;
      status.textContent =
        "Latest 100 recorded entries · newest first · refresh to update. Application events only; container output and host journals are not collected here.";
      renderRegularTable(
        rows,
        "infrastructure-log-" + stream,
        identity,
        ["Time", "Source", "Message"],
        entries.map((item) => [
          options.instant(item.at),
          item.source,
          item.message,
        ]),
        [],
        options.busy,
        {
          noColumnFilter: [0, 2],
          onRowActivate: (index) => {
            const entry = entries[index];
            detail.hidden = false;
            detail.textContent =
              options.instant(entry.at) +
              " · " +
              entry.source +
              "\n" +
              entry.message;
          },
        },
      );
      if (!entries.length)
        status.textContent = "No entries recorded. Refresh to check again.";
    } catch (error) {
      if (generation !== version || identity !== options.identity()) return;
      rows.replaceChildren();
      detail.hidden = true;
      status.textContent =
        "Logs unavailable. Refresh to retry with your current access.";
      throw error;
    } finally {
      if (generation === version && identity === options.identity())
        reload.disabled = false;
    }
  }
  function show(pool: WorkerPool | null, canReadLogs: boolean) {
    const active = panel.contains(document.activeElement)
      ? (document.activeElement as HTMLElement)
      : null;
    const focusedLabel = active?.getAttribute("aria-label"),
      focusedText = active?.tagName === "BUTTON" ? active.textContent : null;
    const selection =
      active instanceof HTMLInputElement
        ? [active.selectionStart, active.selectionEnd]
        : null;
    const focusedTask = active?.dataset.workerTask;
    cancelPoll();
    if (!canReadLogs) closeConsole();
    panel.replaceChildren();
    if (pool) {
      const version = panelVersion;
      timer = setTimeout(() => void refresh(version), 5000);
    }
    if (!pool) {
      selectedTask = null;
      append(panel, "p", "No managed risk worker pool is registered.");
    } else {
      const summary = append(panel, "div");
      summary.className = "infra-metrics";
      for (const [label, value] of [
        ["Requested", String(pool.desired)],
        ["Configured replicas", String(pool.observed ?? "Unknown")],
        ["Installed maximum", String(pool.maximum)],
      ]) {
        const metric = append(summary, "div");
        append(metric, "span", label + ": ");
        append(metric, "strong", value);
      }
      const observation = append(
        panel,
        "p",
        pool.observedAt
          ? "Status checked: " + options.instant(pool.observedAt)
          : "Awaiting controller observation.",
      );
      observation.className = "field-help";
      if (pool.diagnostic) {
        const diagnostic = append(
          panel,
          "p",
          pool.diagnostic.replaceAll("_", " "),
        );
        diagnostic.className = "infra-notice";
        diagnostic.setAttribute("role", "status");
      }
      const controls = append(panel, "div");
      controls.className = "infra-actions";
      if (pool.canScale) {
        for (let count = 1; count <= pool.maximum; count++)
          button(
            controls,
            "Run " + count + (count === 1 ? " worker" : " workers"),
            () => options.scale(pool, count),
          );
        button(controls, "Stop after current jobs", () =>
          options.scale(pool, 0),
        );
      } else
        append(
          controls,
          "span",
          "Worker capacity is read-only for your current access.",
        ).className = "field-help";
      append(
        panel,
        "p",
        "Configured replicas are the last observed service setting; task heartbeats below show worker activity. Stopping closes new claims and lets current jobs finish. Queued jobs remain available when workers resume.",
      ).className = "field-help";
      const map = append(panel, "div");
      map.className = "infra-workload-map";
      map.setAttribute("aria-label", "Observed worker assignments");
      for (const task of pool.tasks) {
        const card = append(map, "article");
        card.className = "infra-workload-node";
        const heading = append(card, "div");
        heading.className = "card-heading";
        append(heading, "h4", task.node);
        heading.append(infrastructureStatus(task.state));
        const body = append(card, "div");
        body.className = "infra-workload-body";
        if (task.workload) {
          append(body, "strong", workloadName(task.workload));
          append(body, "span", requestedWork(task.workload));
          append(
            body,
            "span",
            task.workload.bookCount +
              " " +
              (task.workload.bookCount === 1 ? "book" : "books") +
              " · " +
              (task.workload.run ? "independent run part" : "one retained job"),
          );
        } else
          append(
            body,
            "strong",
            task.state === "busy"
              ? "Scope unavailable"
              : task.state === "stale"
                ? "Heartbeat stale · execution unconfirmed"
                : task.state === "idle"
                  ? "Ready for queued work"
                  : task.state === "draining"
                    ? "Finishing assigned work"
                    : "Awaiting worker heartbeat",
          );
        const inspectButton = append(card, "button", "Inspect worker");
        inspectButton.type = "button";
        inspectButton.className = "secondary";
        inspectButton.setAttribute("aria-label", "Inspect worker " + task.id);
        inspectButton.onclick = () => inspect(task);
      }
      if (pool.tasks.length)
        append(
          panel,
          "p",
          "Assignments refresh every 5 seconds. Scope is shown only for your own authorized, active job. Requested work is not a completion percentage.",
        ).className = "field-help";
      const tasks = append(panel, "div");
      tasks.className = "table-wrap";
      const detail = append(panel, "div");
      detail.className = "infra-worker-detail";
      detail.hidden = true;
      function inspect(task: WorkerTask) {
        selectedTask = task.id;
        detail.replaceChildren();
        detail.hidden = false;
        append(detail, "h4", "Worker " + task.id);
        append(
          detail,
          "p",
          task.node +
            " · " +
            friendly(task.state) +
            " · " +
            (task.seen
              ? "Last heartbeat " + options.instant(task.seen)
              : "Awaiting heartbeat"),
        );
        if (task.workload) {
          const work = task.workload;
          append(detail, "h4", workloadName(work));
          append(
            detail,
            "p",
            requestedWork(work) + " · attempt " + work.attempt,
          );
          const link = append(detail, "a", "Open retained risk job");
          link.href = "#risk/job/" + encodeURIComponent(work.jobId);
          append(
            detail,
            "p",
            work.selectedTradeCount === null
              ? "All eligible holdings in the admitted books"
              : work.selectedTradeCount +
                  " explicitly selected trades; this is the request filter, not an evaluated instrument count.",
          );
          append(
            detail,
            "p",
            work.bookCount +
              " admitted " +
              (work.bookCount === 1 ? "book" : "books") +
              (work.booksTruncated ? " · showing the first 100 by name" : ""),
          );
          const books = append(detail, "div");
          books.className = "table-wrap";
          renderRegularTable(
            books,
            "worker-job-books",
            options.identity(),
            ["Book", "Book ID"],
            work.books.map((book) => [book.name, book.id]),
            [],
            options.busy,
          );
          append(
            detail,
            "p",
            "Workers claim retained jobs or independent sensitivity parts. Instruments and scenario paths are not automatically split between nodes. Evaluated instrument counts are available in completed risk results.",
          ).className = "field-help";
        }
        append(
          detail,
          "p",
          "Worker process state is reported by heartbeat. Process CPU usage, memory usage and uptime are not collected.",
        ).className = "field-help";
      }
      renderRegularTable(
        tasks,
        "risk-worker-tasks",
        options.identity(),
        ["Worker task", "Node", "State", "Last heartbeat", "Engine"],
        pool.tasks.map((task) => [
          task.id,
          task.node,
          infrastructureStatus(task.state),
          task.seen ? options.instant(task.seen) : "Awaiting heartbeat",
          task.engine ?? "Not reported",
        ]),
        [],
        options.busy,
        { onRowActivate: (index) => inspect(pool.tasks[index]) },
      );
      const workerRows = [
        ...tasks.querySelectorAll<HTMLTableRowElement>("tbody tr"),
      ];
      workerRows.forEach((row, index) => {
        row.dataset.workerTask = pool.tasks[index].id;
      });
      const retained = pool.tasks.find((task) => task.id === selectedTask);
      if (retained) {
        inspect(retained);
        // Let the shared table restore its selection and roving keyboard tab stop.
        workerRows
          .find((row) => row.dataset.workerTask === retained.id && !row.hidden)
          ?.click();
      } else selectedTask = null;
      const focused = workerRows.find(
        (row) => row.dataset.workerTask === focusedTask && !row.hidden,
      );
      if (focused) {
        if (!focused.hasAttribute("tabindex")) focused.tabIndex = -1;
        focused.focus({ preventScroll: true });
      }
    }
    const diagnostics = append(panel, "div");
    diagnostics.className = "infra-actions infra-diagnostics";
    if (canReadLogs) {
      button(diagnostics, "Worker app logs", () => logs("worker"));
      button(diagnostics, "Node events", () => logs("node"));
    } else
      append(
        diagnostics,
        "span",
        "Worker logs and node events require diagnostic access.",
      ).className = "field-help";
    const replacement = active
      ? [...panel.querySelectorAll<HTMLElement>("input,select,button")].find(
          (element) =>
            element.tagName === active.tagName &&
            (focusedLabel
              ? element.getAttribute("aria-label") === focusedLabel
              : focusedText !== null && element.textContent === focusedText),
        )
      : undefined;
    replacement?.focus({ preventScroll: true });
    if (replacement instanceof HTMLInputElement && selection)
      replacement.setSelectionRange(selection[0], selection[1]);
  }
  return { clear, show };
}
