import {
  partyChoices,
  partyValue,
  type PartyChoice,
} from "./trade-annotations.js";
import { referenceName } from "./market-view.js";

// D494: the clearing broker, optional executing broker and optional position effect of a futures or futures-option
// execution. The backend requires the clearing broker and validates every choice; nothing here is inferred.
export type PositionEffect = "open" | "close";
export type BrokerParty = {
  id: string;
  revision: number;
  code: string;
  name: string;
};
/** The brokers a revision read states, or null for a revision recorded before brokers were. */
export type ExecutionBrokers = {
  clearingBroker: BrokerParty;
  executingBroker: BrokerParty | null;
  positionEffect: PositionEffect | null;
} | null;
export type BrokerFields = {
  clearingBrokerId: string | null;
  clearingBrokerRevision: number | null;
  executingBrokerId: string | null;
  executingBrokerRevision: number | null;
  positionEffect: PositionEffect | null;
};

const effects: [string, string][] = [
  ["", "Not stated"],
  ["open", "Open"],
  ["close", "Close"],
];

export function brokerFields(brokers: ExecutionBrokers): BrokerFields {
  return {
    clearingBrokerId: brokers?.clearingBroker.id ?? null,
    clearingBrokerRevision: brokers?.clearingBroker.revision ?? null,
    executingBrokerId: brokers?.executingBroker?.id ?? null,
    executingBrokerRevision: brokers?.executingBroker?.revision ?? null,
    positionEffect: brokers?.positionEffect ?? null,
  };
}

/** Detail rows for a revision's brokers. */
export function brokerRows(brokers: ExecutionBrokers): [string, string][] {
  if (!brokers)
    return [
      ["Clearing broker", "Not recorded"],
      ["Executing broker", "Not recorded"],
      ["Position effect", "Not recorded"],
    ];
  const effect = effects.find(
    ([value]) => value === (brokers.positionEffect ?? ""),
  )![1];
  return [
    [
      "Clearing broker",
      referenceName(brokers.clearingBroker.name, brokers.clearingBroker.code),
    ],
    [
      "Executing broker",
      brokers.executingBroker
        ? referenceName(
            brokers.executingBroker.name,
            brokers.executingBroker.code,
          )
        : "None",
    ],
    ["Position effect", effect],
  ];
}

/** Appends the three broker fields to `host`, with ids prefixed by `prefix`. */
export function executionBrokers(prefix: string, host: HTMLElement) {
  function select(name: string, label: string, required: boolean) {
    const wrap = document.createElement("div"),
      caption = document.createElement("label"),
      field = document.createElement("select");
    field.id = `${prefix}-${name}`;
    caption.htmlFor = field.id;
    caption.textContent = label;
    field.required = required;
    wrap.append(caption, field);
    return { wrap, field };
  }
  const clearing = select("clearing-broker", "Clearing broker", true),
    executing = select("executing-broker", "Executing broker", false),
    effect = select("position-effect", "Position effect", false);
  const row = document.createElement("div");
  row.className = "trade-annotation-fields";
  row.append(clearing.wrap, executing.wrap, effect.wrap);
  host.append(row);
  return {
    /** Offers the catalog's counterparty versions and shows `state`, keeping a retained broker version the catalog no longer offers. */
    populate(counterparties: PartyChoice[], state?: BrokerFields) {
      partyChoices(
        clearing.field,
        counterparties,
        state?.clearingBrokerId,
        state?.clearingBrokerRevision,
        null,
      );
      partyChoices(
        executing.field,
        counterparties,
        state?.executingBrokerId,
        state?.executingBrokerRevision,
        null,
        "None",
      );
      effect.field.replaceChildren(
        ...effects.map(([value, label]) => new Option(label, value)),
      );
      effect.field.value = state?.positionEffect ?? "";
    },
    read(): BrokerFields {
      const [clearingBrokerId, clearingBrokerRevision] = partyValue(
          clearing.field,
        ),
        [executingBrokerId, executingBrokerRevision] = partyValue(
          executing.field,
        );
      return {
        clearingBrokerId,
        clearingBrokerRevision,
        executingBrokerId,
        executingBrokerRevision,
        positionEffect: (effect.field.value || null) as PositionEffect | null,
      };
    },
    reset() {
      clearing.field.replaceChildren();
      executing.field.replaceChildren();
      effect.field.replaceChildren();
    },
  };
}
