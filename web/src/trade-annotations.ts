import {
  displayInstant,
  publicText,
  referenceName,
  displayName,
  distinctChoices,
} from "./market-view.js";
export type Trader = {
  id: string;
  revision: number;
  code: string;
  name: string;
};
export type PartyChoice = Trader;
export type PartyCatalog = {
  legalEntities: PartyChoice[];
  counterparties: PartyChoice[];
};
export type Booking = {
  tradeDate: string | null;
  legalEntityId: string | null;
  legalEntityRevision: number | null;
  counterpartyId: string | null;
  counterpartyRevision: number | null;
  legalEntity?: string | null;
  counterparty?: string | null;
};
export type Annotation = Booking & {
  booking?: Booking;
  traderId: string | null;
  traderRevision: number | null;
  memo: string | null;
  trader?: string | null;
  traderCode?: string | null;
  executedAt?: string;
  bookingFacts?: { implementation: string; labelCapturedAt: string };
};
type Editable = Pick<
  Annotation,
  | "memo"
  | "legalEntityId"
  | "legalEntityRevision"
  | "counterpartyId"
  | "counterpartyRevision"
>;

/**
 * The booking facts of a trade revision as a read view lists them: who, when and with whom. The revision's effective time sits beside the
 * trade date and execution time, which the server stamps when the trade is booked (D129), so a backdated trade reads as effective then
 * and booked now.
 */
export function bookingRows(
  state: Annotation & { effectiveAt: string },
  zone: string,
): (readonly [string, string])[] {
  const booking = state.booking ?? state;
  return [
    ["Trader", state.trader ?? "None"],
    ["Effective", displayInstant(state.effectiveAt, zone)],
    ["Trade date · when booked", booking.tradeDate ?? "Not recorded"],
    [
      "Executed · when booked",
      state.executedAt
        ? displayInstant(state.executedAt, zone)
        : "Not recorded",
    ],
    ["Legal entity", booking.legalEntity ?? "None"],
    ["Counterparty", booking.counterparty ?? "None"],
    ["Memo", state.memo ?? "None"],
  ];
}

/** The booking facts a revision's history lists: its trader, memo, trade date and parties, each said when it is absent. */
export function historyBooking(
  state: Annotation,
): (readonly [string, string])[] {
  const booking = state.booking ?? state;
  return [
    ["Trader ID", state.traderCode ?? "None"],
    ["Memo", state.memo ?? "None"],
    ["Trade date · when booked", booking.tradeDate ?? "Not recorded"],
    ["Legal entity", booking.legalEntity ?? "None"],
    ["Counterparty", booking.counterparty ?? "None"],
  ];
}

/** Offers exact party versions in a select, keeping a retained version the catalog no longer offers as a disabled choice. */
export function partyChoices(
  select: HTMLSelectElement,
  rows: PartyChoice[],
  id: string | null | undefined,
  revision: number | null | undefined,
  label: string | null | undefined,
  empty = "Choose…",
) {
  const key = (id: string, revision: number) => JSON.stringify([id, revision]);
  select.replaceChildren(
    new Option(empty, ""),
    ...distinctChoices(
      rows.map((p) => ({
        value: key(p.id, p.revision),
        label: `${referenceName(p.name, p.code)} · revision ${p.revision}`,
      })),
    ).map((p) => new Option(p.label, p.value)),
  );
  if (id && revision) {
    const value = key(id, revision);
    if (!Array.from(select.options).some((o) => o.value === value)) {
      const retained = new Option(
        publicText(
          `${displayName(label ?? "Retained party")} · retained version ${revision}`,
        ),
        value,
      );
      retained.disabled = true;
      select.append(retained);
    }
    select.value = value;
  }
}
/** The exact party version a select made by {@link partyChoices} holds, or none. */
export function partyValue(
  select: HTMLSelectElement,
): [string | null, number | null] {
  return select.value
    ? (JSON.parse(select.value) as [string, number])
    : [null, null];
}

// Shared trade header. Identity and dates are returned by the server, never read
// from controls into a command. Each product editor owns its instrument quantity.
// An execution host, when given, takes the fields of the execution itself (counterparty, trade date, execution time and memo); the rest stay
// in the trade terms host.
export function tradeAnnotations(
  prefix: string,
  zone: () => string,
  execution?: HTMLElement,
) {
  const host = document.getElementById(prefix + "-trade-terms")!;
  const title = document.createElement("h3");
  title.textContent = "Trade terms";
  function input(name: string, label: string, readonly = false) {
    const wrap = document.createElement("div"),
      caption = document.createElement("label"),
      field = document.createElement("input");
    field.id = prefix + "-" + name;
    caption.htmlFor = field.id;
    caption.textContent = label;
    field.type = "text";
    field.readOnly = readonly;
    wrap.append(caption, field);
    return { wrap, field };
  }
  function select(name: string, label: string) {
    const wrap = document.createElement("div"),
      caption = document.createElement("label"),
      field = document.createElement("select");
    field.id = prefix + "-" + name;
    caption.htmlFor = field.id;
    caption.textContent = label;
    field.required = true;
    wrap.append(caption, field);
    return { wrap, field };
  }
  function row(...nodes: HTMLElement[]) {
    const line = document.createElement("div");
    line.className = "trade-annotation-fields";
    line.append(...nodes);
    return line;
  }
  const book = select("book", "Book"),
    trader = input("trader", "Trader", true),
    date = input("trade-date", "Trade date", true),
    executed = input("executed", "Execution time", true),
    entity = select("legal-entity", "Legal entity"),
    party = select("counterparty", "Counterparty");
  date.field.title =
    "Server wall-clock trade date stamped when booked (distinct from the selected market close).";
  executed.field.title =
    "Server wall-clock booking time stamped when booked (distinct from the selected market close).";
  const provenance = document.createElement("p");
  provenance.className = "field-help";
  provenance.hidden = true;
  const memoLabel = document.createElement("label"),
    memo = document.createElement("textarea");
  memo.id = prefix + "-memo";
  memoLabel.htmlFor = memo.id;
  memoLabel.textContent = "Memo";
  memo.maxLength = 4000;
  memo.rows = 2;
  if (execution) {
    host.replaceChildren(
      title,
      row(book.wrap, entity.wrap),
      row(trader.wrap),
      provenance,
    );
    execution.replaceChildren(
      row(party.wrap),
      row(date.wrap, executed.wrap),
      memoLabel,
      memo,
    );
  } else
    host.replaceChildren(
      title,
      row(book.wrap, entity.wrap, party.wrap),
      row(trader.wrap, date.wrap, executed.wrap),
      provenance,
      memoLabel,
      memo,
    );
  let initialMemo: string | null = null,
    executedAt: string | undefined;
  function refresh() {
    executed.wrap.querySelector("label")!.textContent =
      "Execution time · " + zone();
    executed.field.value = executedAt
      ? displayInstant(executedAt, zone())
      : "Server clock when booked";
  }
  return {
    populate(
      actor: Trader,
      catalog: PartyCatalog,
      state?: Partial<Annotation>,
    ) {
      trader.field.value = publicText(state?.trader ?? actor.name);
      date.field.value =
        state?.booking?.tradeDate ??
        state?.tradeDate ??
        "Server clock when booked";
      executedAt = state?.executedAt;
      refresh();
      provenance.hidden =
        state?.bookingFacts?.implementation !== "retained_commit_utc_v1";
      provenance.textContent = provenance.hidden
        ? ""
        : "Booking time recovered from the retained commit. Trader name captured during the data upgrade.";
      initialMemo = state?.memo ?? null;
      memo.value = initialMemo ?? "";
      const booking = state?.booking ?? state;
      partyChoices(
        entity.field,
        catalog.legalEntities,
        booking?.legalEntityId,
        booking?.legalEntityRevision,
        booking?.legalEntity,
      );
      partyChoices(
        party.field,
        catalog.counterparties,
        booking?.counterpartyId,
        booking?.counterpartyRevision,
        booking?.counterparty,
      );
    },
    read(): Editable {
      const [legalEntityId, legalEntityRevision] = partyValue(entity.field);
      const [counterpartyId, counterpartyRevision] = partyValue(party.field);
      return {
        legalEntityId,
        legalEntityRevision,
        counterpartyId,
        counterpartyRevision,
        memo: memo.value === (initialMemo ?? "") ? initialMemo : memo.value,
      };
    },
    refresh,
    reset() {
      entity.field.replaceChildren();
      party.field.replaceChildren();
      trader.field.value = "";
      date.field.value = "";
      executedAt = undefined;
      refresh();
      memo.value = "";
      initialMemo = null;
    },
  };
}
