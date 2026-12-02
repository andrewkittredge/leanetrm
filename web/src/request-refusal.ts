// A refusal the page has no wording of its own for, in the server's words.
import { friendly } from "./market-view.js";
type AffectedBinding = {
  tradeId?: unknown;
  tradeReference?: unknown;
  reason?: unknown;
  reasons?: unknown;
};
type Refusal = {
  code?: unknown;
  message?: unknown;
  affectedBindings?: unknown;
};

const generic =
  "The app could not complete that request. Please refresh and try again.";
// Each reason as the end of a sentence that starts with the number of trades.
const reasons: Record<string, [one: string, many: string]> = {
  exact_bundle_whole_operation_v1: [
    "was booked under other reference or definition versions than the selected market data",
    "were booked under other reference or definition versions than the selected market data",
  ],
  missing_curve_view: [
    "needs a curve the selected market data omits",
    "need a curve the selected market data omits",
  ],
  ppa_definition_revision: [
    "uses a market-data version different from the selected prices",
    "use a market-data version different from the selected prices",
  ],
  ppa_reference_revision: [
    "uses a reference-data version different from the selected inputs",
    "use a reference-data version different from the selected inputs",
  ],
  ppa_terms: [
    "has PPA terms incompatible with the selected inputs",
    "have PPA terms incompatible with the selected inputs",
  ],
};

const advice =
  "Review the affected positions in the Blotter before choosing a different scope.";

// Each affected trade once with every reason as words, and one sentence per reason naming its trades.
function affected(bindings: unknown): {
  trades: { name: string; why: string[] }[];
  sentences: string[];
} {
  const byReason = new Map<string, Set<string>>(),
    byTrade = new Map<string, { name: string; codes: Set<string> }>();
  for (const b of Array.isArray(bindings)
    ? (bindings as AffectedBinding[])
    : []) {
    if (typeof b?.tradeId !== "string") continue;
    // An older response may lack a readable trade reference. Keep its exact ID
    // available so the refusal never hides which positions need attention.
    const trade = byTrade.get(b.tradeId) ?? {
      name: b.tradeId,
      codes: new Set<string>(),
    };
    byTrade.set(b.tradeId, trade);
    if (typeof b.tradeReference === "string" && b.tradeReference.trim())
      trade.name = b.tradeReference;
    for (const code of [
      b.reason,
      ...(Array.isArray(b.reasons) ? b.reasons : []),
    ]) {
      if (typeof code !== "string") continue;
      trade.codes.add(code);
      byReason.set(code, (byReason.get(code) ?? new Set()).add(b.tradeId));
    }
  }
  const words = (reason: string) =>
    reasons[reason] ?? [
      `could not be included (${friendly(reason)})`,
      `could not be included (${friendly(reason)})`,
    ];
  return {
    trades: [...byTrade.values()].map((t) => ({
      name: t.name,
      why: [...t.codes].map((code) => words(code)[0]),
    })),
    sentences: [...byReason].map(([reason, ids]) => {
      const [one, many] = words(reason);
      return `${ids.size} ${ids.size === 1 ? "trade " + one : "trades " + many}: ${[...ids].map((id) => byTrade.get(id)!.name).join(", ")}.`;
    }),
  };
}

function headline(error: Refusal): string {
  // A request the server could not read means the page and the server disagree, which a refresh resolves.
  return error.code === "ppa_definition_revision" ||
    error.code === "ppa_reference_revision"
    ? "The selected market data does not match every trade."
    : error.code !== "request_format" &&
        typeof error.message === "string" &&
        error.message.trim()
      ? error.message.trim()
      : generic;
}

export function requestRefusal(error: Refusal): string {
  const { sentences } = affected(error.affectedBindings);
  return sentences.length
    ? [headline(error), ...sentences, advice].join("\n")
    : headline(error);
}

/** A refusal for a screen that lists the affected trades: its message, each trade with every reason, and what to do. */
export function refusalParts(error: Refusal): {
  message: string;
  trades: string[][];
  advice: string;
} {
  const trades = affected(error.affectedBindings).trades.map(
    ({ name, why }) => {
      const text = why.join("; ");
      return [name, text.charAt(0).toUpperCase() + text.slice(1)];
    },
  );
  return {
    message: headline(error),
    trades,
    advice: trades.length ? advice : "",
  };
}
