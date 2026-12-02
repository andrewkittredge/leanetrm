// The risk report's presets (blotter-desk.md, Risk report inline): Shock every held contract and Parallel shift. Which targets
// shock what the books hold is the backend's to say, in the catalog's held targets; the browser takes those targets by their id,
// never matching curves or contracts itself, and pairs each with the size the person entered for its price unit.
import {
  scenarioShift,
  type ScenarioShift,
  type ScenarioTarget,
} from "./risk-scenarios.js";
import type { ShockOwner } from "./shock-defaults.js";

export type Preset = "held" | "parallel";
export type PresetCatalog = {
  scenarioTargets: ScenarioTarget[];
  heldContractTargets: string[];
  heldCurveTargets: string[];
};
export type RiskLimits = {
  maxHoldingsBumps: number;
  maxBooksBumps: number;
  maxStress: number;
  maxParts: number;
};

export function riskLimits(value: unknown): RiskLimits {
  const limits = value as RiskLimits | null;
  if (
    !limits ||
    ["maxHoldingsBumps", "maxBooksBumps", "maxStress", "maxParts"].some(
      (key) =>
        !Number.isSafeInteger(limits[key as keyof RiskLimits]) ||
        limits[key as keyof RiskLimits] < 1,
    ) ||
    limits.maxParts !==
      Math.floor(limits.maxBooksBumps / limits.maxHoldingsBumps)
  )
    throw Error(
      "The risk catalog limits are missing or inconsistent. Reload it.",
    );
  return { ...limits };
}

const inconsistent = "The risk catalog is inconsistent. Reload it.";
// The kind of target each preset shocks: a whole contract, or a whole curve.
const presetKinds: Readonly<Record<Preset, string>> = {
  held: "contract",
  parallel: "parallel",
};

/** The targets a preset shocks, in the order the catalog offers them. A held target the catalog does not offer, or one of another kind, is refused. */
export function presetTargets(
  catalog: PresetCatalog,
  kind: Preset,
): ScenarioTarget[] {
  const ids =
    kind === "held" ? catalog.heldContractTargets : catalog.heldCurveTargets;
  if (!Array.isArray(ids)) throw Error(inconsistent);
  const named = new Set(ids),
    targets = catalog.scenarioTargets.filter((target) => named.has(target.id));
  if (
    named.size !== ids.length ||
    targets.length !== ids.length ||
    targets.some((target) => target.kind !== presetKinds[kind])
  )
    throw Error(inconsistent);
  return targets;
}

/**
 * What a preset does not shock, by the catalog's labels: the held prices no whole-contract target covers, or the held curves no
 * whole-curve target covers. A catalog that does not say is refused, never read as saying none.
 */
export function presetGaps(
  catalog: {
    heldContractsWithoutTarget: string[];
    heldCurvesWithoutTarget: string[];
  },
  kind: Preset,
): string[] {
  const gaps =
    kind === "held"
      ? catalog.heldContractsWithoutTarget
      : catalog.heldCurvesWithoutTarget;
  if (!Array.isArray(gaps) || gaps.some((gap) => typeof gap !== "string"))
    throw Error(inconsistent);
  return gaps;
}

/** The price units the targets are quoted in, each once, in the order the targets first name them: one shock size is asked for each. */
export function sizesByUnit(targets: ScenarioTarget[]): string[] {
  return [...new Set(targets.map((target) => target.unit))];
}

/** The bumps of a run in parts of the limit supplied by its admitted catalog. */
export function splitBumps<T>(bumps: T[], limit: number): T[][] {
  if (!Number.isInteger(limit) || limit < 1)
    throw Error("A part holds a positive whole number of bumps.");
  const parts: T[][] = [];
  for (let start = 0; start < bumps.length; start += limit)
    parts.push(bumps.slice(start, start + limit));
  return parts;
}

// D502: the default shock the catalog states for a target from the curves that publish it. Only a configured one has a size.
const shockStatuses = new Set(["configured", "missing", "conflict", "invalid"]);
function curveDefault(target: ScenarioTarget): string | null {
  const offered = target.shockDefault;
  if (
    !offered ||
    !shockStatuses.has(offered.status) ||
    (offered.status === "configured") !==
      (typeof offered.size === "string" && offered.size !== "")
  )
    throw Error(inconsistent);
  return offered.status === "configured" ? offered.size : null;
}

/**
 * Which of a preset's targets are shocked by their curves' default sizes, when the person runs with them, and which take the size
 * entered for their price unit: a target whose curves have no default, or defaults that do not agree, always takes an entered size.
 */
export function presetSizing(
  targets: ScenarioTarget[],
  useDefaults: boolean,
): { defaulted: ScenarioTarget[]; entered: ScenarioTarget[] } {
  if (!useDefaults) return { defaulted: [], entered: targets };
  const defaulted = targets.filter((target) => curveDefault(target) !== null);
  return {
    defaulted,
    entered: targets.filter((target) => !defaulted.includes(target)),
  };
}

/**
 * The curves the catalog states with no default among the targets' sources, each once in the order first named: those a number of
 * trading ticks can size, and custom curves, whose computed output has no tick and needs an amount stated for it (D502).
 */
export function ownersWithoutDefault(targets: ScenarioTarget[]): {
  ticked: ShockOwner[];
  custom: ShockOwner[];
} {
  const seen = new Set<string>(),
    ticked: ShockOwner[] = [],
    custom: ShockOwner[] = [];
  for (const target of targets) {
    curveDefault(target);
    for (const source of target.shockDefault!.sources as {
      owner: ShockOwner;
      default: unknown;
    }[]) {
      const key = JSON.stringify(source.owner);
      if (source.default !== null || seen.has(key)) continue;
      seen.add(key);
      (source.owner.kind === "custom_curve" ? custom : ticked).push(
        source.owner,
      );
    }
  }
  return { ticked, custom };
}

/** The bumps of a preset: each target shocked by its curves' default or by the size entered for its price unit, which those units need. */
export function presetRequest(
  targets: ScenarioTarget[],
  sizes: Record<string, string>,
  convention: string,
  useDefaults: boolean,
): ScenarioShift[] {
  const sizing = presetSizing(targets, useDefaults);
  const entered = new Map(
    sizesByUnit(sizing.entered).map((unit) => {
      const size = Object.hasOwn(sizes, unit) ? sizes[unit].trim() : "";
      if (!size) throw Error(`Enter a shock size for ${unit}.`);
      return [unit, size] as const;
    }),
  );
  return targets.map((target) =>
    scenarioShift(
      target,
      sizing.defaulted.includes(target)
        ? curveDefault(target)!
        : entered.get(target.unit)!,
      convention,
    ),
  );
}

/**
 * Works through a run's parts in order, each once the one before it has ended, and stops before the next once the run is no longer the
 * run on screen (`stale`) or a part's work says to stop by returning false. Whether every part was worked.
 */
export async function runParts<T>(
  parts: readonly T[],
  stale: () => boolean,
  work: (part: T, index: number) => Promise<boolean>,
): Promise<boolean> {
  for (const [index, part] of parts.entries()) {
    if (stale() || !(await work(part, index))) return false;
  }
  return true;
}
