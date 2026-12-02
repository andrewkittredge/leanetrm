import { lngCashTerms } from "./lng-cash-labels.js";
import {
  certifiedLngProfile,
  type LngCertifiedCash,
} from "./physical-lng-model.js";
import { displayPaymentDate } from "./payment-date.js";
import type { Holding } from "./desk-model.js";
import type { DetailRead, TermSection } from "./position-panel.js";
import { displayExactInstant, friendly } from "./market-view.js";
import {
  requireBoundInstrumentSides,
  renderInstrumentSides,
  type InstrumentSideGroup,
} from "./instrument-sides.js";
type Api = <T>(path: string, body?: unknown) => Promise<T>;
export type LngTerms = {
  certifiedCash?: LngCertifiedCash;
  loadFrom: string;
  loadTo: string;
  dischargeFrom: string;
  dischargeTo: string;
  quantity: string;
  quantityCode: string;
  quantityUnit: string;
  conversionCode: string | null;
  direction: string;
  considerationDirection: string;
  fixedPrice: string;
  paymentAt: string;
  profile: string;
  incoterms: { edition: string; rule: string; namedPlace: string };
};
export async function readLngView(
  api: Api,
  context: Record<string, unknown>,
  h: Holding,
): Promise<DetailRead> {
  const detail = await api<{
    head: {
      revision: number;
      instrument_id: string;
      request: LngTerms;
      energy_quantity: string;
    };
    physical: Record<string, string>;
    sideGroups: InstrumentSideGroup[];
  }>("trading/lng", {
    context: { ...context, convention: "trading_workspace_v1" },
    tradeId: h.tradeId,
    bindingId: h.bindingId,
    revision: Number(h.revision),
    instrumentType: "physical_lng",
  });
  if (
    String(detail.head.revision) !== h.revision ||
    detail.head.instrument_id !== h.bindingId
  )
    throw Error("The LNG position changed. Refresh the Blotter.");
  const composition = requireBoundInstrumentSides(
    detail.sideGroups,
    h.bindingId,
  );
  const t = detail.head.request,
    p = detail.physical;
  return {
    amend: {
      allowed: false,
      reason:
        "Booked LNG economic terms are immutable. The certified cash profile records custody actuals and cash through Delivery and Billing.",
    },
    view: (zone) => ({
      termsLabel: "Physical overview",
      terms: [
        {
          title: "Physical LNG cargo",
          rows: [
            ["Trade", h.tradeReference],
            ["Instrument", h.instrumentReference],
            ["Book", h.book],
            ["Value measure", "Contractual PV"],
            ["Product", p.product_name],
            ["Profile", friendly(t.profile)],
          ],
        },
        ...lngInstrumentSections(detail, zone),
      ],
      termsContent: (host: HTMLElement) =>
        renderInstrumentSides(host, composition, { zone, retained: true }),
      history: [
        {
          title: `Revision ${h.revision}`,
          rows: [
            ["Booked", displayExactInstant(h.executedAt, zone)],
            ["Booker", h.trader ?? ""],
            ["Trade date", h.booking.tradeDate ?? "Unavailable"],
          ],
        },
      ],
    }),
  };
}

export type LngInstrumentFacts = {
  head: {
    revision: number;
    instrument_id: string;
    request: LngTerms;
    energy_quantity: string;
  };
  physical: Record<string, string>;
};
export function lngInstrumentSections(
  detail: LngInstrumentFacts,
  zone: string,
): TermSection[] {
  const t = detail.head.request,
    p = detail.physical;
  return [
    {
      title: "Loading",
      rows: [
        ["Terminal", p.load_facility_name],
        ["Custody point", p.load_custody_name],
        [
          "Window",
          `${displayExactInstant(t.loadFrom, zone)} to ${displayExactInstant(t.loadTo, zone)} · exclusive`,
        ],
      ],
    },
    {
      title: "Discharge",
      rows: [
        ["Terminal", p.discharge_facility_name],
        ["Custody point", p.discharge_custody_name],
        [
          "Window",
          `${displayExactInstant(t.dischargeFrom, zone)} to ${displayExactInstant(t.dischargeTo, zone)} · exclusive`,
        ],
        ["Physical direction", friendly(t.direction)],
        [
          "Original quantity",
          `${t.quantity} ${p.input_unit ?? friendly(t.quantityUnit)}`,
        ],
        ["Input specification", friendly(t.quantityCode)],
        ["Gross discharge energy", `${detail.head.energy_quantity} ${p.unit}`],
        [
          "Mass-energy conversion",
          t.conversionCode ? friendly(t.conversionCode) : "Direct energy",
        ],
        ["Pricing source · derived", p.curve_name],
      ],
    },
    {
      title: "Incoterms",
      rows: [
        ["Edition", p.edition_name],
        ["Rule", p.rule_name],
        ["Named place", p.place_name],
      ],
    },
    ...(t.profile === certifiedLngProfile && t.certifiedCash
      ? [
          {
            title: "Certified cash contract",
            rows: lngCashTerms(t.certifiedCash),
          } satisfies TermSection,
        ]
      : []),
    {
      title: "Fixed consideration",
      rows: [
        ["Cash direction", friendly(t.considerationDirection)],
        ["Fixed price", t.fixedPrice],
        [
          "Price unit",
          `${p.currency} / ${p.unit} · multiplier ${p.multiplier}`,
        ],
        ["Payment", displayPaymentDate(t.paymentAt)],
      ],
    },
  ];
}
