import type {
  SideCalendarPolicy,
  SideCalendarCatalogRow,
} from "./side-calendar.js";
import type { PaymentOptions, PaymentInput } from "./swap-contract.js";
import type { Measures, InspectionRow, Exact, Reference } from "./ppa-view.js";
export type DataRow = Record<string, string | number | boolean | null>;
export type Frame = {
  id: string;
  name: string;
  at: string;
  ppaBundle?: {
    definitionRevisionId: string;
    referenceCatalogId: string;
    referenceRevisionId: string;
  } | null;
};
export type Slot = { role: string; ordinal: number };
export type Quantity = {
  kind: string;
  sources: string[];
  stage: string | null;
  capacity: string | null;
  energy: string | null;
  hours: {
    membership: string;
    touProduct: string | null;
    touVersion: number | null;
    calendar: string | null;
  } | null;
  slots: Slot[];
  assets: string[];
  hourlyProfile?: { implementation: string; factors: string[] };
};
export type FixedPrice = {
  kind: string;
  quantity: string;
  multiplier: string;
  price: string | null;
  rate: string | null;
  baseDate: string | null;
  basis: string | null;
  steps: { from: string; price: string }[];
};
export type PriceSettlement = {
  mode: "curve_target" | "override";
  index: string | null;
  projectionPolicy: "forward_curve_no_basis_v1" | null;
};
export type Side = {
  calendarPolicy: SideCalendarPolicy;
  kind: string;
  quantity: Quantity;
  paymentRule: PaymentInput;
  location: string | null;
  fixedPrice: FixedPrice | null;
  indexPrice: {
    curve: string;
    quantity: string;
    multiplier: string;
    indexMultiplier: string;
    adder: string;
    settlement: PriceSettlement | null;
  } | null;
  attribute: {
    quantity: string;
    conversion: string | null;
    eligibility: string | null;
    holding: string | null;
    disposition: string | null;
    rule: string | null;
  } | null;
};
export type Member = {
  role: string;
  ordinal: number;
  coefficient: string;
  side: Side;
};
export type Terms = {
  definitionRevisionId: string;
  referenceCatalogId: string;
  referenceRevisionId: string;
  delivery: {
    clock: string;
    intervalMinutes: number;
    from: string;
    to: string;
  };
  currency: string;
  unitQuantity: string;
  discounting: boolean;
  implementation: string;
  normalizationAssets: string[];
  memberships: Member[];
};
export type MemberTemplate = {
  role: string;
  ordinal: number;
  sideKind: string;
  sideKinds: string[];
  quantityKinds: string[];
  linkedSlots: Slot[];
  linkRoles: string[];
};
export type Template = {
  id: string;
  label: string;
  implementation: string;
  members: MemberTemplate[];
  optionalMembers: MemberTemplate[];
};
export type Catalog = {
  settlementPreview: import("./ppa-cash-preview.js").SettlementCapability;
  sideCalendars: SideCalendarCatalogRow[];
  breakEven: {
    compositions: string[];
    selectedRole: string;
    measures: string[];
    quoteRounding: string[];
  };
  knownAt: string;
  implementation: string;
  definitions: { revisionId: string };
  reference: { catalogId: string; revisionId: string };
  compositionTemplates: Template[];
  compositions: string[];
  roles: string[];
  quantityKinds: string[];
  priceKinds: string[];
  cadences: number[];
  policies: { pendingActuals: string[]; [key: string]: unknown };
  authoringPolicies: {
    instrumentImplementations: string[];
    quantityStages: string[];
    hourMemberships: string[];
    escalationBases: string[];
    certificateEligibility: string[];
    certificateHolding: string[];
    certificateDisposition: string[];
    capacityRules: string[];
    discounting: boolean[];
  };
  paymentOptions: PaymentOptions;
  books: { id: string; name: string; portfolio: string }[];
  legalEntities: { id: string; revision: number; name: string }[];
  counterparties: { id: string; revision: number; name: string }[];
  references: {
    currencies: DataRow[];
    quantitySpecs: DataRow[];
    quantityGroups: {
      contract: DataRow[];
      energy: DataRow[];
      certificate: DataRow[];
      capacity: DataRow[];
    };
    units: DataRow[];
    clocks: DataRow[];
    calendars: DataRow[];
    locations: DataRow[];
    priceIndices: DataRow[];
  };
  definitionsMetadata: {
    generationAssets: DataRow[];
    assetVersions: DataRow[];
    volumeSources: DataRow[];
    priceCurves: DataRow[];
  };
  touVersions: DataRow[];
  contextTouVersions: DataRow[];
  limits: Record<string, number>;
};
export type Binding = {
  trade_id: string;
  revision: number;
  binding_id: string;
  instrument_id: string;
  coverage_from: string;
  coverage_to: string;
  quantity: string;
};
export type Head = DataRow & {
  trade_id: string;
  revision: number;
  book_id: string;
  action: string;
};
export type Editor = {
  currencyLabels?: {
    reference: import("./desk-model.js").Reference;
    label: string;
  }[];
  tradeId: string;
  knownAt: string;
  head: Head;
  bindings: Binding[];
  instruments: {
    instrumentId: string;
    identity?: string;
    terms: Terms;
    sideIds: { role: string; ordinal: number; sideId: string }[];
  }[];
  history: Head[];
  revisionBindings: {
    revision: number;
    operationId: string;
    bindings: {
      bindingId: string;
      instrumentId: string;
      coverageFrom: string;
      coverageTo: string;
      quantity: string;
    }[];
  }[];
};
export type Period = {
  month: string;
  rows: number;
  kind: string;
  quantityState: string;
  economicClass: string;
  coverage: string;
  valueAt: string;
  quantitySpecification: Reference;
  quantity: Exact;
  amount: Exact;
  presentValue: Exact | null;
};
export type Preview = Measures & {
  currency: { code: string };
  contractQuantitySpecification: { code: string } | null;
  scope: {
    product: string;
    scope: string;
    selectedIds: string[];
    explicitSubset: boolean;
  };
  bindings: {
    tradeId: string | null;
    revision: number | null;
    bindingId: string;
    instrumentId: string;
    identity: string;
    quantity: string;
    coverage: { from: string; to: string };
    measures: Measures;
    sides: {
      sideId: string;
      role: string;
      ordinal: number;
      coefficient: string;
      measures: Measures & { periods: Period[]; rows: InspectionRow[] };
      receipt: Record<string, unknown>;
    }[];
  }[];
  receipt: Record<string, unknown>;
  detail?: {
    bindingId: string;
    sideId: string;
    draftSide?: Slot | null;
    month: string;
    total: number;
    offset: number;
    limit: number;
    hasMore: boolean;
    rows: InspectionRow[];
  };
};
