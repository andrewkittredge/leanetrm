import { publicText, marketTypeName, type MarketType } from "./market-view.js";
import type { Context } from "./date-editor.js";
import { validFrameCatalog, type FrameCatalog } from "./frame-catalog.js";
import type { LiveSelection } from "./live-context.js";
import { isCurveKind, kindsVersion, type CurveKind } from "./curve-kinds.js";
import { isCommodityIcon, type CommodityIcon } from "./commodity-icons.js";

import type { FrameClose } from "./close-sessions.js";
// close names a recorded close's session and business day (D334); a working snapshot has none.
export type FrameSummary = {
  id: string;
  name: string;
  at: string;
  businessDate: string;
  originCloseId?: string | null;
  close?: FrameClose | null;
};
export type NavigationCategory = {
  code: string;
  name: string;
  icon: CommodityIcon;
};
// A commodity curve names its commodity. An interest-rate curve has none; its market type identifies it. Its kind is the backend's (D259).
export type CatalogueSource = Readonly<{
  definitionRevisionId: string;
  referenceCatalogId: string;
  referenceRevisionId: string;
}>;
export function isCatalogueSource(value: unknown): value is CatalogueSource {
  if (!value || typeof value !== "object") return false;
  const source = value as CatalogueSource;
  return [
    source.definitionRevisionId,
    source.referenceCatalogId,
    source.referenceRevisionId,
  ].every((id) => typeof id === "string" && id.length > 0);
}
export type NavigationCurve = {
  source: CatalogueSource;
  code: string;
  name: string;
  marketType: MarketType;
  category: NavigationCategory | null;
  kind: CurveKind;
};
export type CurveConfiguration = {
  curve: string;
  id: string | null;
  version: number | null;
  kind: "native" | "definition";
  canEdit: boolean;
  reason: string | null;
};
export const curveConfigurationAction = (value: CurveConfiguration) =>
  value.kind === "native"
    ? "Inspect configuration"
    : value.canEdit
      ? "Edit definition"
      : "Inspect definition";
export type MarketNavigation = {
  kind: "market_navigation";
  kindsVersion: typeof kindsVersion;
  profile: string;
  context: Context | null;
  restoreKey?: string;
  live?: LiveSelection | null;
  definitionRevision: { catalogId: string; revisionId: string };
  referenceRevision: { catalogId: string; revisionId: string };
  futuresConvention: string;
  example: { at: string; curve: string } | null;
  initialFrameIds: string[];
  frames: FrameSummary[];
  curveNames: { code: string; name: string }[];
  curves: NavigationCurve[];
  curveConfigurations: CurveConfiguration[];
  frameCatalog?: FrameCatalog;
};

export function validateMarketNavigation(value: MarketNavigation) {
  const text = (value: unknown) =>
    typeof value === "string" && value.length > 0;
  const revision = (value: MarketNavigation["definitionRevision"]) =>
    value && text(value.catalogId) && text(value.revisionId);
  if (
    !value ||
    value.kind !== "market_navigation" ||
    value.kindsVersion !== kindsVersion ||
    !text(value.profile) ||
    !text(value.futuresConvention) ||
    !revision(value.definitionRevision) ||
    !revision(value.referenceRevision) ||
    (value.context !== null &&
      (!value.context ||
        !text(value.context.contextId) ||
        !text(value.context.effectiveOn) ||
        !text(value.context.knownAt))) ||
    (value.live != null &&
      (!value.context ||
        !text(value.live.id) ||
        !Number.isSafeInteger(value.live.generation) ||
        value.live.generation < 1 ||
        value.live.policy !==
          "selected_facts_latest_committed_corrections_v1")) ||
    (value.example !== null &&
      (!value.example ||
        !text(value.example.at) ||
        !text(value.example.curve))) ||
    !Array.isArray(value.curves) ||
    value.curves.some(
      (c) =>
        !c ||
        !isCatalogueSource(c.source) ||
        !text(c.code) ||
        !text(c.name) ||
        !["futures", "forwards", "mixed", "rates"].includes(c.marketType) ||
        !isCurveKind(c.kind) ||
        (c.marketType === "rates"
          ? c.category !== null
          : !c.category ||
            !text(c.category.code) ||
            !text(c.category.name) ||
            !isCommodityIcon(c.category.icon)),
    ) ||
    new Set(value.curves.map((c) => c.code)).size !== value.curves.length ||
    conflictingLabels(value.curves) ||
    !Array.isArray(value.curveConfigurations) ||
    value.curveConfigurations.some(
      (c) =>
        !c ||
        !value.curves.some((listed) => listed.code === c.curve) ||
        !["native", "definition"].includes(c.kind) ||
        typeof c.canEdit !== "boolean" ||
        (c.canEdit ? c.reason !== null : !text(c.reason)) ||
        (c.kind === "native"
          ? c.id !== null || c.version !== null || c.canEdit
          : !text(c.id) || !Number.isSafeInteger(c.version) || c.version! < 1),
    ) ||
    new Set(value.curveConfigurations.map((c) => c.curve)).size !==
      value.curveConfigurations.length ||
    !Array.isArray(value.curveNames) ||
    value.curveNames.some((c) => !c || !text(c.code) || !text(c.name)) ||
    !Array.isArray(value.frames) ||
    value.frames.some(
      (f) =>
        !f ||
        !text(f.id) ||
        !text(f.name) ||
        !text(f.at) ||
        !text(f.businessDate) ||
        !/^\d{4}-\d{2}-\d{2}$/.test(f.businessDate) ||
        (f.originCloseId != null && !text(f.originCloseId)) ||
        (f.close != null &&
          (!text(f.close.session) ||
            !text(f.close.businessDate) ||
            f.businessDate !== f.close.businessDate ||
            !f.originCloseId)) ||
        Object.keys(f).some(
          (k) =>
            ![
              "at",
              "businessDate",
              "id",
              "name",
              "originCloseId",
              "close",
            ].includes(k),
        ),
    ) ||
    new Set(value.frames.map((f) => f.id)).size !== value.frames.length ||
    (value.frameCatalog !== undefined &&
      !validFrameCatalog(value.frameCatalog)) ||
    (value.frames.some((f) => !!f.originCloseId) &&
      !validFrameCatalog(value.frameCatalog!)) ||
    !Array.isArray(value.initialFrameIds) ||
    value.initialFrameIds.some((id) => !value.frames.some((f) => f.id === id))
  )
    throw Error(
      "The market navigation is missing or inconsistent. Refresh and try again.",
    );
  return value;
}
// Curves reading the same commodity row must agree. Another reference revision can rename it.
function conflictingLabels(curves: NavigationCurve[]) {
  const labels = new Map<string, string>();
  for (const { category, source } of curves) {
    if (!category) continue;
    const row = JSON.stringify([
      source.referenceCatalogId,
      source.referenceRevisionId,
      category.code,
    ]);
    if (labels.has(row) && labels.get(row) !== category.name) return true;
    labels.set(row, category.name);
  }
  return false;
}

function categoryName(category: NavigationCategory) {
  const name = publicText(category.name.replace(/^Synthetic /, ""));
  return name.charAt(0).toUpperCase() + name.slice(1);
}
export function navigationCurveKind(curve: NavigationCurve) {
  const type = marketTypeName(curve.marketType);
  return curve.category ? `${categoryName(curve.category)} · ${type}` : type;
}
function commodityLabels(curves: NavigationCurve[]) {
  const names = new Map<string, Set<string>>();
  for (const { category } of curves) {
    if (!category) continue;
    const labels = names.get(category.code) ?? new Set<string>();
    labels.add(categoryName(category));
    names.set(category.code, labels);
  }
  return new Map(
    [...names].map(([code, labels]) => [code, [...labels].sort().join(" / ")]),
  );
}
export function navigationCategories(navigation: MarketNavigation) {
  return [...commodityLabels(navigation.curves)]
    .map(([code, name]) => ({ code, name }))
    .sort((a, b) => a.name.localeCompare(b.name));
}
// A null commodity lists all markets. Groups are keyed by commodity, or by market type when browsing by type
// or for curves without a commodity, so equal names never merge them.
export function navigationGroups(
  navigation: MarketNavigation,
  by: "commodity" | "marketType",
  commodity: string | null,
  type: string,
) {
  const groups = new Map<
    string,
    { key: string; name: string; curves: NavigationCurve[] }
  >();
  const labels = commodityLabels(navigation.curves);
  for (const curve of navigation.curves) {
    if (
      (commodity !== null && curve.category?.code !== commodity) ||
      (type !== "all" && curve.marketType !== type)
    )
      continue;
    const category = by === "commodity" ? curve.category : null,
      key = category
        ? "commodity:" + category.code
        : "type:" + curve.marketType;
    const group = groups.get(key) ?? {
      key,
      name: category
        ? labels.get(category.code)!
        : marketTypeName(curve.marketType),
      curves: [],
    };
    group.curves.push(curve);
    groups.set(key, group);
  }
  return [...groups.values()]
    .sort((a, b) => a.name.localeCompare(b.name))
    .map(({ key, name, curves }) => ({
      key,
      name,
      curves: curves.sort((a, b) => a.name.localeCompare(b.name)),
    }));
}
