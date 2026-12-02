import {
  attachReadReferences,
  readReferenceHeaders,
} from "./read-references.js";
import {
  onWorkspaceLeave,
  releaseView,
  workspaceDocument,
} from "./workspace-view.js";
import { readRetainedSideTrade } from "./retained-side-trade-view.js";
import {
  withSideSchedules,
  genericPositionView,
} from "./position-schedules.js";
import { readLngView } from "./lng-trade-view.js";
import { requestDeadlines } from "./request-deadline.js";
import { readCrudeView } from "./crude-trade-view.js";
import { readOptionView } from "./futures-option-view.js";
import { readGasView } from "./gas-trade-view.js";
import { readParkLoanView } from "./park-loan-trade-view.js";
import { readTransportView } from "./transport-trade-view.js";
import { readHeatRateCallView } from "./heat-rate-call-view.js";
import { readGasStorageView } from "./gas-storage-view.js";
import { prepareAmountDisplay } from "./amount-display.js";
import {
  commodityColors,
  holdingFormats,
  positionRows,
  type Holding,
} from "./desk-model.js";
import { displayInstant, publicText, setCurveNames } from "./market-view.js";
import { readSelectedPosition } from "./position-facts.js";
import { setupPositionPanel, type DetailRead } from "./position-panel.js";
import {
  positionWindowRequest,
  readPositionWindowUrl,
  positionWindowNames,
  type PositionWindowSelection,
} from "./position-window-selection.js";
import { readPpaView } from "./ppa-trade-view.js";
import { readSwapView } from "./swap-editor.js";
import { readTradeView } from "./trade-editor.js";

const get = <T extends HTMLElement = HTMLElement>(id: string) =>
  document.getElementById(id) as T;
const error = get("position-window-error"),
  detail = get("position-window-detail"),
  retry = get<HTMLButtonElement>("position-window-retry");
type Api = <T>(
  path: string,
  body?: unknown,
  signal?: AbortSignal,
) => Promise<T>;
// The window reads its trade and can reconcile an earlier option request; new lifecycle actions belong to the main workspace.
const operations = new Set([
  "bootstrap?includeFrames=false&includeAccess=true",
  "options/holding",
  "options/status",
  "tickets/description",
  "tickets/trade",
  "tickets/choices",
  "trading/crude",
  "trading/lng",
  "trading/gas",
  "physical/power-trades/get",
  "rec/trades/get",
  "trading/position",
  "trading/side-schedules",
  "trading/side-schedules/pivot",
  "ppa/schedules/pivot",
  "futures/editor",
  "swaps/editor",
  "swaps/quantity-schedule",
  "trade-formats/read",
  "ppa/editor",
  "ppa/preview",
  "ppa/inspect",
  "amounts/display",
]);
let detach: (() => void) | undefined;
let controller: AbortController | undefined,
  generation = 0,
  loading = false,
  selection: PositionWindowSelection | undefined,
  reader: Api,
  readerActor = "";
const panel = setupPositionPanel(
  {
    element: (name) => get("position-window-" + name),
    form: (on) => {
      if (on) throw Error("This trade window is read only.");
    },
    reveal() {},
    focusForm() {},
  },
  {
    zone: () => selection!.zone,
    busy: () => loading,
    canAmend: () => false,
    tabs: ["terms", "schedules", "history"],
    curveListed: () => false,
    context: () => JSON.stringify(selection),
    read: async (h, formats) => {
      const api = reader,
        actor = readerActor,
        context = {
          ...positionWindowRequest(selection!).context,
          convention:
            h.instrumentType === "future"
              ? "contract_lot_execution_pnl_v2"
              : "independent_side_financial_swap_v2",
        };
      const value: DetailRead = await (h.instrumentType === "gas_storage"
        ? readGasStorageView(api, context, h, { recorded, working: null })
        : h.instrumentType === "heat_rate_call"
          ? readHeatRateCallView(api, context, h)
          : h.instrumentType === "futures_option"
            ? readOptionView(api, context, h, {
                actor: () => actor,
                recorded,
                surface: null,
              })
            : h.instrumentType === "physical_gas_transport"
              ? readTransportView(api, context, h, { actor: () => actor })
              : h.instrumentType === "physical_gas_park_loan" ||
                  h.instrumentType === "physical_gas_park_custody"
                ? readParkLoanView(api, context, h, { actor: () => actor })
                : h.instrumentType === "physical_lng"
                  ? readLngView(api, context, h)
                  : h.instrumentType === "physical_crude"
                    ? readCrudeView(api, context, h)
                    : h.instrumentType === "physical_gas"
                      ? readGasView(api, context, h, {
                          zone: () => selection!.zone,
                          onDenied: denied,
                          actor: () => actor,
                          readOnly: true,
                        })
                      : h.instrumentType === "operating_right" ||
                          h.instrumentType === "rec_forward"
                        ? readRetainedSideTrade(api, context, h)
                        : h.instrumentType === "ppa"
                          ? readPpaView(
                              api,
                              context,
                              h,
                              selection!.context.knownAt,
                            )
                          : h.instrumentType === "future"
                            ? readTradeView(api, context, h, formats)
                            : h.instrumentType === "financial_swap" ||
                                h.instrumentType === "heat_rate"
                              ? readSwapView(api, context, h, formats, {
                                  busy: () => loading,
                                  act: async (work) => {
                                    await work();
                                  },
                                  settle() {
                                    throw Error(
                                      "This trade window is read only.",
                                    );
                                  },
                                })
                              : genericPositionView(h));
      const read = withSideSchedules(value, api, context, h, denied);
      return {
        ...read,
        view: (zone) => ({ ...read.view(zone), actions: undefined }),
      };
    },
    amendment: {
      open() {
        throw Error("This trade window is read only.");
      },
      shown: () => false,
      close: async () => {},
    },
    onDenied: denied,
  },
);

// An event is recorded at current knowledge, which this window, reading at the knowledge it was opened with, does not show: once one is,
// the window says so, once, and offers no further event until the trade is opened again from the Blotter.
let recordedHere = false;
const recordedNote =
  " · An event was recorded at current knowledge: open the trade again from the Blotter to read it.";
function recorded() {
  recordedHere = true;
  showRecorded();
}
function showRecorded() {
  const line = get("position-window-context");
  if (recordedHere && !line.textContent!.endsWith(recordedNote))
    line.textContent += recordedNote;
}
function denied() {
  fail("Current authority no longer permits this trade read.");
}
function clearTrade() {
  panel.clear();
  detail.hidden = true;
  setCurveNames([]);
  document.title = "Trade details · LeanETRM";
  get("position-window-title").textContent = "Trade details";
  get("position-window-context").textContent = "";
  for (const name of ["context", "knownAt", "asOf"])
    delete detail.dataset[name];
}
function fail(message: string) {
  clearTrade();
  error.textContent = publicText(message);
  error.hidden = false;
}
async function load() {
  const started = ++generation;
  controller?.abort();
  const current = (controller = new AbortController());
  clearTrade();
  error.textContent = "";
  error.hidden = true;
  loading = true;
  retry.disabled = true;
  document.body.setAttribute("aria-busy", "true");
  try {
    selection = readPositionWindowUrl(location.href);
    const picked = selection,
      root =
        picked.example === "exchange" ? "/examples/exchange/api/" : "/api/";
    let csrf = "";
    const deadlines = requestDeadlines();
    async function request<T>(
      path: string,
      body?: unknown,
      signal?: AbortSignal,
    ): Promise<T> {
      const response = await fetch(root + path, {
        method: body === undefined ? "GET" : "POST",
        credentials: "same-origin",
        headers: {
          ...readReferenceHeaders(body),
          ...(picked.viewId
            ? {
                "X-OpenETRM-View": picked.viewId,
                "X-OpenETRM-Document": workspaceDocument,
                ...(path.startsWith("bootstrap?")
                  ? { "X-OpenETRM-Reattach": "attach" }
                  : {}),
              }
            : {}),
          ...(body === undefined
            ? {}
            : { "Content-Type": "application/json", "X-Preview-CSRF": csrf }),
        },
        body: body === undefined ? undefined : JSON.stringify(body),
        signal: AbortSignal.any([
          current.signal,
          AbortSignal.timeout(deadlines.milliseconds(path)),
          ...(signal ? [signal] : []),
        ]),
      });
      if (!response.ok) {
        const refusal = await response.json().catch(() => ({}));
        const message =
          response.status === 401
            ? "Sign in to the workspace, then read this trade again."
            : (refusal.message ?? "The retained trade could not be read.");
        if (
          started === generation &&
          (response.status === 401 || response.status === 403)
        )
          fail(message);
        throw Object.assign(Error(message), {
          code: refusal.code ?? "request_failed",
        });
      }
      return attachReadReferences(
        (await response.json()) as T,
        response.headers.get("X-OpenETRM-Read-References"),
      );
    }
    const api: Api = async <T>(
      path: string,
      body?: unknown,
      signal?: AbortSignal,
    ) => {
      if (!operations.has(path))
        throw Error(
          "This trade window supports authorized reads and earlier request status only.",
        );
      const value = await request<T>(path, body, signal);
      if (path !== "amounts/display")
        await prepareAmountDisplay(value, (body) =>
          request<string[]>("amounts/display", body, signal),
        );
      return value;
    };
    const boot = await request<{
      requestDeadlines: unknown;
      csrfToken: string;
      profile: string | null;
    }>("bootstrap?includeFrames=false&includeAccess=true");
    deadlines.read(boot.requestDeadlines);
    if (!boot.profile || !boot.csrfToken)
      throw Error("Open this trade from an authorized Blotter session.");
    csrf = boot.csrfToken;
    if (picked.viewId) {
      const view = picked.viewId;
      detach = () => releaseView(root, csrf, view);
    }
    const response = await api<{ curveNames: unknown }>(
      "trading/position",
      positionWindowRequest(picked),
    );
    const read = readSelectedPosition(
        response,
        picked.context,
        picked.asOf,
        picked,
      ),
      h: Holding = read.holding;
    if (started !== generation || current.signal.aborted) return;
    setCurveNames(positionWindowNames(response.curveNames));
    reader = api;
    readerActor = boot.profile;
    loading = false;
    document.title = `${h.tradeReference} · Trade details · LeanETRM`;
    get("position-window-title").textContent = publicText(h.tradeReference);
    get("position-window-context").textContent =
      `As of ${displayInstant(read.asOf, picked.zone)} · Known at ${displayInstant(read.context.knownAt, picked.zone)} · Read only`;
    showRecorded();
    detail.dataset.context = read.context.contextId;
    detail.dataset.knownAt = read.context.knownAt;
    detail.dataset.asOf = read.asOf;
    detail.hidden = false;
    panel.show({
      holding: h,
      row: positionRows([h])[0],
      formats: holdingFormats(h),
      color: commodityColors([h.commodity.code]).get(h.commodity.code)!,
      risk: { state: "none" },
    });
  } catch (refusal) {
    if (started === generation && !current.signal.aborted)
      fail(
        refusal instanceof Error
          ? refusal.message
          : "The retained trade could not be read.",
      );
  } finally {
    if (started === generation) {
      loading = false;
      retry.disabled = false;
      document.body.setAttribute("aria-busy", "false");
      panel.sync();
    }
  }
}
retry.onclick = () => void load();
get("position-window-close").onclick = () => window.close();
window.addEventListener("hashchange", () => void load());
onWorkspaceLeave(() => {
  detach?.();
  generation++;
  controller?.abort();
  panel.clear();
});
void load();
