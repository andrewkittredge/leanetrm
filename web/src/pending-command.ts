import {
  attachReadReferences,
  cloneRead,
  readReferences,
} from "./read-references.js";
import { isCrudeOperation, isLngCash } from "./trade-requests.js";
/** A request the page sends, kept exactly as it was first sent. Its `label` says what it is, for the person, and is never sent. */
export type RequestCommand = {
  operationId: string;
  path: string;
  body: Record<string, unknown>;
  uncertain?: boolean;
  label?: string;
};

// Once sent, a command keeps its identity and economics through uncertain replies.
export class PendingCommand {
  command: RequestCommand | undefined;
  constructor(
    private readonly knownRejection: (
      code: string | undefined,
    ) => boolean = () => false,
  ) {}
  begin(
    path: string,
    body: Record<string, unknown>,
    newId: () => string = () => crypto.randomUUID(),
    label?: string,
  ): RequestCommand {
    if (this.command) {
      if (
        this.command.path !== path ||
        JSON.stringify(this.command.body) !== JSON.stringify(body)
      )
        throw Error(
          "Review the outstanding request before changing its details. You can retry the original request or discard it after checking recent changes.",
        );
      return this.command;
    }
    return (this.command = {
      operationId: newId(),
      path,
      body: cloneRead(body),
      ...(label === undefined ? {} : { label }),
    });
  }
  clear() {
    this.command = undefined;
  }
  sending() {
    const previouslyUncertain = this.command?.uncertain === true;
    if (this.command) this.command.uncertain = true;
    return previouslyUncertain;
  }
  failed(
    code: string | undefined,
    previouslyUncertain = this.command?.uncertain === true,
  ) {
    if (!this.command) return;
    // A denied retry says nothing about the preceding uncertain transaction.
    const deskRefusal =
      code?.startsWith("desk_") &&
      !code.endsWith("_outcome_unknown") &&
      /\/(book|amend)$/.test(this.command.path);
    if ((deskRefusal || this.knownRejection(code)) && !previouslyUncertain)
      this.clear();
    else this.command.uncertain = true;
  }
}

// A local receipt is untrusted transport state, never write authority. Preserve
// the exact operation/body for status recovery or an authorized idempotent retry,
// and the label that names it for the person.
export function restoreTradeRequest(
  value: unknown,
): RequestCommand | undefined {
  if (!value || typeof value !== "object" || Array.isArray(value)) return;
  const saved = value as Record<string, unknown>;
  if (
    typeof saved.path !== "string" ||
    (!isCrudeOperation(saved.path) &&
      !isLngCash(saved.path) &&
      ![
        "gas/operations/record",
        "gas/operations/configure",
        "gas/quantities/record",
        "gas/billing/determine",
        "gas/bills/issue",
        "gas/payments/record",
        "facilities/quantities/record",
        "facilities/operations/record",
        "gas/transport/capacity/record",
        "gas/transport/routes/record",
        "delivery/workbench/gas-transport/record",
        "delivery/workbench/gas-transport/nominations/record",
        "futures/book",
        "futures/amend",
        "swaps/book",
        "swaps/amend",
        "swaps/settlement/determine",
        "swaps/settlement/payment",
        "swaps/settlement/net",
        "swaps/netting/record",
        "tickets/book",
        "tickets/amend",
        "tickets/gas-locations/book",
        "options/book",
        "heat-rate-calls/book",
        "gas-storage/book",
        "options/exercise",
        "options/assignment",
        "options/instruction",
      ].includes(saved.path)) ||
    typeof saved.operationId !== "string" ||
    !saved.operationId ||
    !saved.body ||
    typeof saved.body !== "object" ||
    Array.isArray(saved.body)
  )
    return;
  return {
    path: saved.path,
    operationId: saved.operationId,
    body: cloneRead(saved.body as Record<string, unknown>),
    ...(saved.uncertain === true ? { uncertain: true } : {}),
    ...(typeof saved.label === "string" ? { label: saved.label } : {}),
  };
}

/** Actor-scoped transport retention survives editor remounts even when browser storage fails. */
export function actorTransport<T>(
  key: () => string,
  storage: () => Pick<Storage, "getItem" | "setItem" | "removeItem">,
) {
  const memory = new Map<string, T | null>();
  function readStored(actor: string): T | null {
    return attachReadReferences(
      JSON.parse(storage().getItem(actor) ?? "null") as T | null,
      storage().getItem(actor + ":read-references"),
    );
  }
  return {
    // Read both entries as a fresh page would, bypassing the in-memory fallback.
    readStored(): T | null {
      try {
        return readStored(key());
      } catch {
        return null;
      }
    },

    write(value: T | undefined) {
      const actor = key();
      memory.set(actor, value === undefined ? null : cloneRead(value));
      try {
        if (value === undefined) {
          storage().removeItem(actor);
          storage().removeItem(actor + ":read-references");
        } else {
          const metadata = readReferences(value);
          if (Object.keys(metadata).length)
            storage().setItem(
              actor + ":read-references",
              JSON.stringify(metadata),
            );
          else storage().removeItem(actor + ":read-references");
          storage().setItem(actor, JSON.stringify(value));
        }
      } catch {
        /* The exact actor-owned command remains in memory. */
      }
    },
    read(): T | null {
      const actor = key();
      if (memory.has(actor)) return cloneRead(memory.get(actor)!);
      try {
        const value = readStored(actor);
        memory.set(actor, value);
        return cloneRead(value);
      } catch {
        return null;
      }
    },
  };
}
