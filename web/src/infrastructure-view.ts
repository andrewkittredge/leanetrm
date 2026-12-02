import { friendly, displayName } from "./market-view.js";
import { renderRegularTable } from "./regular-table.js";

export type InfrastructureNode = {
  clusterId: string;
  id: string;
  version: number;
  name: string;
  role: string;
  state: string;
  availability: string;
  cpuNano: number;
  memoryBytes: number;
  observedAt: string;
  stale: boolean;
  actions: string[];
};
type Options = {
  identity: () => string;
  instant: (value: string) => string;
  busy: () => boolean;
  act: (work: () => Promise<void>) => Promise<void>;
  mutate: (path: string, body: Record<string, unknown>) => Promise<void>;
};

export function infrastructureStatus(value: string) {
  const badge = document.createElement("span");
  badge.className = "infra-status";
  badge.textContent = friendly(value);
  badge.dataset.tone = [
    "ready",
    "idle",
    "active",
    "applied",
    "completed",
  ].includes(value)
    ? "good"
    : ["busy", "running", "queued", "pause", "drain"].includes(value)
      ? "waiting"
      : ["failed", "down", "stale"].includes(value)
        ? "warning"
        : "neutral";
  return badge;
}

export function setupInfrastructure(
  host: HTMLElement,
  details: HTMLElement,
  options: Options,
) {
  const labels: Record<string, string> = {
    pause: "Pause scheduling",
    active: "Resume scheduling",
    drain: "Drain idle node",
  };
  function clear() {
    host.replaceChildren();
    details.replaceChildren();
    details.hidden = true;
  }
  function inspect(node: InfrastructureNode) {
    details.replaceChildren();
    details.hidden = false;
    const heading = document.createElement("div");
    heading.className = "card-heading";
    const title = document.createElement("h4");
    title.textContent = displayName(node.name);
    const close = document.createElement("button");
    close.type = "button";
    close.className = "secondary";
    close.textContent = "Close node details";
    close.onclick = () => {
      details.replaceChildren();
      details.hidden = true;
    };
    heading.append(title, close);
    const facts = document.createElement("dl");
    facts.className = "infra-facts";
    for (const [label, value] of [
      ["Role", friendly(node.role)],
      ["Health", node.stale ? "Stale observation" : friendly(node.state)],
      ["Scheduling", friendly(node.availability)],
      ["CPU capacity", String(node.cpuNano / 1e9) + " CPUs"],
      ["Memory capacity", String(node.memoryBytes / 1048576) + " MiB"],
      ["Observed", options.instant(node.observedAt)],
    ]) {
      const term = document.createElement("dt"),
        description = document.createElement("dd");
      term.textContent = label;
      description.textContent = value;
      facts.append(term, description);
    }
    const availability = document.createElement("p");
    availability.className = "field-help";
    availability.textContent = node.actions.some((a) => labels[a])
      ? "Use the row actions to change scheduling. Pause leaves existing tasks running. Drain idle node requires all tasks to be terminal and prevents new placement."
      : node.stale
        ? "This observation is stale. Refresh Jobs for current status before changing scheduling."
        : node.role === "manager"
          ? "Manager nodes are read-only here. Manager maintenance belongs to the cluster operator."
          : node.state !== "ready"
            ? "This node is not ready. Scheduling controls require a fresh, ready worker observation."
            : "No controls are available for your current access and this node’s state. Controls require a registered installation operator, an eligible worker and no conflicting work. Workspace administration alone does not grant infrastructure control.";
    const telemetry = document.createElement("p");
    telemetry.className = "field-help";
    telemetry.textContent =
      "CPU and memory show node capacity. Live process usage and host uptime are not collected. Host restart, removal and shell access remain with the cluster operator.";
    details.append(heading, facts, availability, telemetry);
    details.scrollIntoView({ block: "nearest" });
  }
  function show(nodes: InfrastructureNode[]) {
    details.replaceChildren();
    details.hidden = true;
    renderRegularTable(
      host,
      "jobs-nodes",
      options.identity(),
      [
        "Node",
        "Role",
        "Health",
        "Scheduling",
        "CPUs",
        "Memory (MiB)",
        "Observed",
        "Actions",
      ],
      nodes.map((node) => {
        const actions = document.createElement("div");
        actions.className = "infra-actions";
        const view = document.createElement("button");
        view.type = "button";
        view.className = "secondary";
        view.textContent = "View details";
        view.setAttribute(
          "aria-label",
          "View node details for " + displayName(node.name),
        );
        view.onclick = () => {
          if (!options.busy()) inspect(node);
        };
        actions.append(view);
        for (const action of node.actions) {
          if (!labels[action]) continue;
          const control = document.createElement("button");
          control.type = "button";
          control.className = "secondary";
          control.textContent = labels[action];
          control.onclick = () => {
            if (!options.busy())
              void options.act(() =>
                options.mutate("infrastructure/availability", {
                  clusterId: node.clusterId,
                  nodeId: node.id,
                  expectedVersion: node.version,
                  availability: action,
                }),
              );
          };
          actions.append(control);
        }
        if (!node.actions.some((action) => labels[action])) {
          const reason = document.createElement("span");
          reason.className = "field-help";
          reason.textContent = "No controls available";
          actions.append(reason);
        }
        return [
          displayName(node.name),
          friendly(node.role),
          infrastructureStatus(node.stale ? "stale" : node.state),
          infrastructureStatus(node.availability),
          String(node.cpuNano / 1e9),
          String(node.memoryBytes / 1048576),
          options.instant(node.observedAt),
          actions,
        ];
      }),
      [4, 5],
      options.busy,
      { noColumnFilter: [7], onRowActivate: (index) => inspect(nodes[index]) },
    );
  }
  return { show, clear };
}
