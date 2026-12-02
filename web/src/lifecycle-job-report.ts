import { evidenceText } from "./evidence-display.js";
import { displayName, friendly } from "./market-view.js";
import { renderRegularTable } from "./regular-table.js";
import { closeSweepJobName, SWEEP_ACTIONS } from "./close-sweep.js";
const sweepReasons: Readonly<Record<string, string>> = {
  owner_quota: "Job limit reached",
  dispatch_limit: "Page dispatch limit reached",
  lifecycle_schedule_settings: "Lifecycle settings need review",
  lifecycle_schedule_source: "Lifecycle source needs review",
  lifecycle_profile_revision: "Lifecycle configuration needs review",
  lifecycle_swap_occurrence: "Swap period needs review",
};
const element = <K extends keyof HTMLElementTagNameMap>(
  tag: K,
  text?: string,
) => {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  return node;
};
type Result = {
  runId: string;
  sourceContextId: string;
  knownAt: string;
  mode: "manual" | "review" | "automatic" | "discovery";
  recordedAt: string;
  proposal: unknown;
  outcome: unknown;
};
type Sweep = {
  source: {
    session: string;
    from: string;
    to: string;
    actions: string[];
    physicalDelivery: boolean;
  };
  sweptThrough: { id: string; businessDate: string; at: string } | null;
  inProgress: string | null;
  scans: {
    closeId: string | null;
    businessDate: string | null;
    items: number;
    dispatched: number;
    backpressure: boolean;
    recordedAt: string;
    dispatch: {
      action: string;
      tradeId: string;
      bindingId: string;
      occurrenceId: string;
      assessment: string;
      state: string | null;
      reason: string | null;
      jobId: string | null;
    }[];
  }[];
};
type Report = {
  sweep?: Sweep;
  job: { id: string; name: string; state: string };
  close: { id: string; name: string; at: string; businessDate: string } | null;
  definition: {
    kind?: string;
    action?: string;
    target?: { handler?: string };
    policyId?: string;
    policyRevision?: number;
    settings?: unknown;
    source?: unknown;
  };
  scope?: {
    counts: Record<string, number>;
    executed: number;
    proposals: number;
    childJobs: number;
    scanSourceRunId: string | null;
    completedSourceRunId: string | null;
  };
  results: Result[];
};
export function setupLifecycleJobReport(
  host: HTMLElement,
  o: {
    api: <T>(path: string, body?: unknown) => Promise<T>;
    act: (work: () => Promise<void>) => Promise<void>;
    busy: () => boolean;
    identity: () => string;
    instant: (at: string) => string;
    openLifecycle?: () => void;
  },
) {
  let generation = 0,
    report: Report | undefined;
  function draw() {
    host.replaceChildren();
    host.hidden = !report;
    if (!report) return;
    host.append(
      element("h3", closeSweepJobName(report.job.name)),
      element("p", `Lifecycle task · ${friendly(report.job.state)}`),
    );
    if (report.close)
      host.append(
        element(
          "p",
          `${displayName(report.close.name)} · business date ${report.close.businessDate} · ${o.instant(report.close.at)}`,
        ),
      );
    else if (report.sweep) {
      const sweep = report.sweep,
        source = sweep.source;
      host.append(
        element(
          "p",
          `Close lifecycle sweep · session ${friendly(source.session)} · business days ${source.from} to ${source.to} (end not included)`,
        ),
        element(
          "p",
          `${source.actions.map((a) => SWEEP_ACTIONS[a] ?? friendly(a)).join(", ")} · physically delivered occurrences ${source.physicalDelivery ? "dispatched" : "reported only"}`,
        ),
        element(
          "p",
          sweep.inProgress
            ? "A close is being swept."
            : sweep.sweptThrough
              ? `Last close swept: business day ${sweep.sweptThrough.businessDate} (${o.instant(sweep.sweptThrough.at)}).`
              : "No close has been swept yet.",
        ),
      );
      const table = element("div");
      host.append(table);
      renderRegularTable(
        table,
        "lifecycle-sweep",
        o.identity(),
        [
          "Business day",
          "Page recorded",
          "Action",
          "Trade",
          "Binding",
          "Occurrence",
          "Assessment",
          "Dispatch",
          "Child job",
          "Reason",
        ],
        sweep.scans.flatMap((scan) =>
          scan.dispatch.map((d) => [
            scan.businessDate ?? "",
            o.instant(scan.recordedAt),
            SWEEP_ACTIONS[d.action] ?? friendly(d.action),
            d.tradeId,
            d.bindingId,
            d.occurrenceId,
            friendly(d.assessment),
            d.state ? friendly(d.state) : "",
            d.jobId ?? "",
            d.reason
              ? Object.hasOwn(sweepReasons, d.reason)
                ? sweepReasons[d.reason]
                : friendly(d.reason)
              : "",
          ]),
        ),
        [],
        o.busy,
      );
      host.append(
        element(
          "p",
          "Each row is one occurrence a page assessed. Queued child tasks appear in the jobs list; a reported occurrence was not dispatched.",
        ),
      );
    } else
      host.append(
        element("p", "Gas delivery processing · retained operating inputs"),
      );
    if (report.scope) {
      const scope = report.scope;
      host.append(
        element(
          "p",
          scope.scanSourceRunId
            ? "Scan in progress"
            : scope.completedSourceRunId
              ? "Selected scope assessed"
              : "Scan has not started",
        ),
        element(
          "p",
          `Executed bills: ${scope.executed} · Review proposals: ${scope.proposals} · Child jobs: ${scope.childJobs}`,
        ),
        element(
          "p",
          Object.entries(scope.counts)
            .map(([state, count]) => `${state.replaceAll("_", " ")}: ${count}`)
            .join(" · "),
        ),
        element(
          "p",
          "Assessment counts describe the most recent inspected inputs. Queued work and proposals do not establish a completed bill.",
        ),
      );
    }
    if (!report.results.length)
      host.append(
        element("p", "No completed lifecycle occurrence is retained yet."),
      );
    const labels = {
      manual: "Manual action required",
      review: "Review required",
      automatic: "Executed under the saved policy",
      discovery: "Scope page assessed",
    };
    for (const result of report.results) {
      const section = element("section");
      section.append(
        element("h4", labels[result.mode]),
        element(
          "p",
          `Known as of ${o.instant(result.knownAt)} · recorded ${o.instant(result.recordedAt)}`,
        ),
      );
      if (result.mode === "review" && !report.close)
        section.append(
          element(
            "p",
            "The task retained a billing proposal. Reopen the trade’s Billing & corrections view to review its current quantity evidence before recording cash.",
          ),
        );
      if (result.mode === "review" && report.close)
        section.append(
          element(
            "p",
            "The task prepared a proposal without recording financial effects. Open Lifecycle, select this recorded close and review the occurrence against its current native state before recording it.",
          ),
        );
      const details = element("details");
      details.append(element("summary", "Retained occurrence evidence"));
      const body = element("pre");
      body.textContent = evidenceText({
        runId: result.runId,
        sourceContextId: result.sourceContextId,
        policy: {
          id: report.definition.policyId,
          revision: report.definition.policyRevision,
        },
        settings: report.definition.settings,
        proposal: result.proposal,
        outcome: result.outcome,
      });
      details.append(body);
      section.append(details);
      host.append(section);
    }
    if (o.openLifecycle && report.close) {
      const open = element("button", "Open Lifecycle");
      open.type = "button";
      open.className = "secondary";
      open.disabled = o.busy();
      open.onclick = () => {
        if (!o.busy()) o.openLifecycle!();
      };
      host.append(open);
    }
  }
  return {
    async load(id: string) {
      const version = ++generation,
        actor = o.identity();
      const value = await o.api<Report>(
        "jobs/lifecycle/" + encodeURIComponent(id),
      );
      if (version !== generation || actor !== o.identity()) return;
      if (
        value?.job?.id !== id ||
        ((!value.close?.id || !value.close.at) &&
          value.definition?.kind !== "gas_billing_scope" &&
          !(
            value.definition?.kind === "lifecycle_close_sweep" &&
            value.sweep &&
            Array.isArray(value.sweep.scans) &&
            value.sweep.scans.every((s) => Array.isArray(s.dispatch))
          ) &&
          value.definition?.target?.handler !== "gas_billing") ||
        !Array.isArray(value.results) ||
        value.results.some(
          (r) =>
            !["manual", "review", "automatic", "discovery"].includes(r.mode) ||
            !r.runId ||
            !r.sourceContextId ||
            !r.knownAt,
        )
      )
        throw Error(
          "The lifecycle task reply did not retain its exact source and occurrence. Refresh Jobs.",
        );
      report = value;
      draw();
    },
    reset() {
      generation++;
      report = undefined;
      host.replaceChildren();
      host.hidden = true;
    },
    refresh: draw,
  };
}
