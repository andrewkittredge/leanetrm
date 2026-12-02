import test from "node:test";
import assert from "node:assert/strict";
import {
  ownersWithoutDefault,
  presetGaps,
  presetRequest,
  presetSizing,
  presetTargets,
  runParts,
  sizesByUnit,
  splitBumps,
  riskLimits,
} from "../dist/risk-presets.js";

test("risk catalogs must supply coherent limits and callers keep their own immutable copy", () => {
  const supplied = {
    maxHoldingsBumps: 3,
    maxBooksBumps: 12,
    maxParts: 4,
    maxStress: 2,
  };
  const captured = riskLimits(supplied);
  supplied.maxStress = 9;
  assert.equal(captured.maxStress, 2);
  for (const invalid of [
    undefined,
    null,
    {},
    { ...captured, maxParts: 5 },
    { ...captured, maxStress: 0 },
    { ...captured, maxHoldingsBumps: 1.5 },
  ])
    assert.throws(
      () => riskLimits(invalid),
      /limits are missing or inconsistent/,
    );
});

const gas = "USD/MMBtu",
  power = "USD/MWh";
const target = (id, kind, unit) => ({
  id,
  label: `Synthetic ${id}`,
  coordinate: "market_quote",
  kind,
  unit,
  factor: { coordinate: "market_quote", target: { kind, curve: { code: id } } },
});
// A catalog as the backend states it: the targets it offers, in its own order, and which of them shock what the books hold.
const contracts = Array.from({ length: 12 }, (_, n) =>
  target(`contract-${n}`, "contract", n < 7 ? gas : power),
);
const catalog = {
  scenarioTargets: [
    target("curve-gas", "parallel", gas),
    ...contracts.slice().reverse(),
    target("curve-power", "parallel", power),
    target("points", "points", gas),
  ],
  heldContractTargets: contracts.map((t) => t.id),
  heldCurveTargets: ["curve-power", "curve-gas"],
};

test("Shock every held contract takes the held contract targets the catalog names, in the order the catalog offers them", () => {
  const held = presetTargets(catalog, "held");
  assert.equal(held.length, 12);
  assert.deepEqual(
    held.map((t) => t.id),
    catalog.scenarioTargets
      .filter((t) => t.kind === "contract")
      .map((t) => t.id),
    "catalog order, not the order the ids were listed in",
  );
  assert.ok(
    held.every((t) => catalog.scenarioTargets.includes(t)),
    "the targets are the catalog's own, never rebuilt",
  );
});

test("Parallel shift takes the held whole-curve targets the catalog names", () => {
  assert.deepEqual(
    presetTargets(catalog, "parallel").map((t) => t.id),
    ["curve-gas", "curve-power"],
  );
});

test("a held target the catalog does not offer, or of another kind than its preset shocks, is an inconsistent catalog", () => {
  const message = { message: "The risk catalog is inconsistent. Reload it." };
  assert.throws(
    () =>
      presetTargets(
        {
          ...catalog,
          heldContractTargets: [...catalog.heldContractTargets, "unknown"],
        },
        "held",
      ),
    message,
  );
  assert.throws(
    () =>
      presetTargets({ ...catalog, heldCurveTargets: ["unknown"] }, "parallel"),
    message,
  );
  assert.throws(
    () =>
      presetTargets({ ...catalog, heldContractTargets: ["points"] }, "held"),
    message,
  );
  assert.throws(
    () =>
      presetTargets(
        { ...catalog, heldCurveTargets: ["contract-0"] },
        "parallel",
      ),
    message,
  );
  assert.throws(
    () =>
      presetTargets(
        { ...catalog, heldContractTargets: ["contract-0", "contract-0"] },
        "held",
      ),
    message,
  );
});

test("sizes are asked for once for each unit the targets are quoted in, in the order the targets first name them", () => {
  assert.deepEqual(sizesByUnit(presetTargets(catalog, "held")), [power, gas]);
  assert.deepEqual(sizesByUnit([]), []);
});

test("bumps use the supplied server limit, preserve order, and require an explicit positive whole limit", () => {
  const bumps = Array.from({ length: 17 }, (_, n) => n);
  assert.deepEqual(
    splitBumps(bumps, 3).map((part) => part.length),
    [3, 3, 3, 3, 3, 2],
  );
  assert.deepEqual(splitBumps(bumps, 3).flat(), bumps);
  assert.deepEqual(splitBumps(bumps.slice(0, 16), 16), [bumps.slice(0, 16)]);
  assert.deepEqual(
    splitBumps(bumps.concat(bumps), 16).map((part) => part.length),
    [16, 16, 2],
  );
  assert.deepEqual(splitBumps([], 3), []);
  assert.deepEqual(
    splitBumps(bumps, 5).map((part) => part.length),
    [5, 5, 5, 2],
  );
  for (const limit of [undefined, 0, -1, 1.5, Number.NaN])
    assert.throws(() => splitBumps(bumps, limit), /positive whole number/);
});

test("a preset shocks each target by the size entered for its unit, under the convention the catalog names", () => {
  const targets = [contracts[0], contracts[8]];
  assert.deepEqual(
    presetRequest(
      targets,
      { [gas]: "0.10", [power]: "1" },
      "synthetic-convention",
      false,
    ),
    [
      {
        factor: contracts[0].factor,
        size: "0.10",
        convention: "synthetic-convention",
      },
      {
        factor: contracts[8].factor,
        size: "1",
        convention: "synthetic-convention",
      },
    ],
  );
  const [shift] = presetRequest(
    [contracts[0]],
    { [gas]: " 0.25 " },
    "synthetic-convention",
    false,
  );
  assert.equal(
    shift.size,
    "0.25",
    "the size is sent as entered, without the spaces around it",
  );
  shift.factor.target.curve.code = "changed";
  assert.equal(
    contracts[0].factor.target.curve.code,
    "contract-0",
    "the factor is the catalog's, copied",
  );
});

test("a unit without a size is refused by name, and so is the first unit when no size is entered at all", () => {
  assert.throws(
    () =>
      presetRequest(
        [contracts[0], contracts[8]],
        { [gas]: "0.10" },
        "c",
        false,
      ),
    { message: "Enter a shock size for USD/MWh." },
  );
  assert.throws(
    () =>
      presetRequest(
        [contracts[0], contracts[8]],
        { [gas]: "0.10", [power]: "  " },
        "c",
        false,
      ),
    { message: "Enter a shock size for USD/MWh." },
  );
  assert.throws(
    () => presetRequest([contracts[8], contracts[0]], {}, "c", false),
    { message: "Enter a shock size for USD/MWh." },
  );
  assert.throws(
    () => presetRequest([contracts[0], contracts[8]], {}, "c", false),
    { message: "Enter a shock size for USD/MMBtu." },
  );
});

test("what a preset does not shock is the catalog's own list, and a catalog without that list is inconsistent", () => {
  const named = {
    ...catalog,
    heldContractsWithoutTarget: ["Synthetic output · 2021-01-01 to 2021-02-01"],
    heldCurvesWithoutTarget: ["Synthetic output curve"],
  };
  assert.deepEqual(presetGaps(named, "held"), [
    "Synthetic output · 2021-01-01 to 2021-02-01",
  ]);
  assert.deepEqual(presetGaps(named, "parallel"), ["Synthetic output curve"]);
  assert.deepEqual(
    presetGaps({ ...named, heldContractsWithoutTarget: [] }, "held"),
    [],
    "an empty list says every held price has a target",
  );
  const message = { message: "The risk catalog is inconsistent. Reload it." };
  const { heldContractsWithoutTarget, ...noPrices } = named,
    { heldCurvesWithoutTarget, ...noCurves } = named;
  assert.throws(() => presetGaps(noPrices, "held"), message);
  assert.throws(() => presetGaps(noCurves, "parallel"), message);
  assert.throws(
    () => presetGaps({ ...named, heldContractsWithoutTarget: null }, "held"),
    message,
  );
  assert.throws(
    () => presetGaps({ ...named, heldCurvesWithoutTarget: [7] }, "parallel"),
    message,
  );
});

test("a run's parts are worked one after another, in order, each once the one before it has ended", async () => {
  const events = [];
  assert.equal(
    await runParts(
      ["a", "b", "c"],
      () => false,
      async (part, index) => {
        events.push(`start ${part} ${index}`);
        await new Promise((resolve) => setTimeout(resolve, 1));
        events.push(`end ${part}`);
        return true;
      },
    ),
    true,
  );
  assert.deepEqual(events, [
    "start a 0",
    "end a",
    "start b 1",
    "end b",
    "start c 2",
    "end c",
  ]);
  assert.equal(
    await runParts(
      [],
      () => false,
      async () => {
        throw Error("there is no part to work");
      },
    ),
    true,
  );
});

test("a run stops before its next part once it is no longer the run on screen, or once a part says to stop", async () => {
  let stale = false;
  const started = [];
  assert.equal(
    await runParts(
      [1, 2, 3],
      () => stale,
      async (part) => {
        started.push(part);
        if (part === 2) stale = true;
        return true;
      },
    ),
    false,
  );
  assert.deepEqual(
    started,
    [1, 2],
    "the part under way ends, and no other starts",
  );
  started.length = 0;
  assert.equal(
    await runParts(
      [1, 2, 3],
      () => false,
      async (part) => {
        started.push(part);
        return part !== 2;
      },
    ),
    false,
  );
  assert.deepEqual(started, [1, 2]);
  started.length = 0;
  assert.equal(
    await runParts(
      [1],
      () => true,
      async (part) => {
        started.push(part);
        return true;
      },
    ),
    false,
  );
  assert.deepEqual(started, [], "a run already left starts nothing");
});

// D502: the catalog states each target's default shock from its curves; a preset uses the configured ones only when asked to.
const offered = (t, status, size = null) => ({
  ...t,
  shockDefault: {
    status,
    size,
    reason: status === "configured" ? null : "Synthetic reason",
    sources: [],
  },
});
test("with curve defaults, each target with a configured default is shocked by it and only the other targets' units ask for a size", () => {
  const targets = [
    offered(contracts[0], "configured", "0.02"),
    offered(contracts[1], "missing"),
    offered(contracts[8], "conflict"),
    offered(contracts[9], "configured", "0.5"),
  ];
  const sizing = presetSizing(targets, true);
  assert.deepEqual(
    sizing.defaulted.map((t) => t.id),
    ["contract-0", "contract-9"],
  );
  assert.deepEqual(
    sizesByUnit(sizing.entered),
    [gas, power],
    "a missing or conflicting default leaves its unit asking for a size",
  );
  assert.deepEqual(
    presetRequest(targets, { [gas]: "0.1", [power]: "1" }, "c", true).map(
      (s) => s.size,
    ),
    ["0.02", "0.1", "1", "0.5"],
  );
  assert.deepEqual(
    presetRequest([targets[0], targets[3]], {}, "c", true).map((s) => s.size),
    ["0.02", "0.5"],
    "no size is asked when every target has a default",
  );
  assert.throws(() => presetRequest(targets, { [gas]: "0.1" }, "c", true), {
    message: "Enter a shock size for USD/MWh.",
  });
});
test("without curve defaults every target takes the size entered for its unit, whatever its curve says", () => {
  const targets = [
    offered(contracts[0], "configured", "0.02"),
    offered(contracts[8], "configured", "0.5"),
  ];
  assert.deepEqual(presetSizing(targets, false).defaulted, []);
  assert.deepEqual(
    presetRequest(targets, { [gas]: "0.1", [power]: "1" }, "c", false).map(
      (s) => s.size,
    ),
    ["0.1", "1"],
  );
});
test("a target whose default the catalog does not state, or states without a size, is an inconsistent catalog", () => {
  const message = { message: "The risk catalog is inconsistent. Reload it." };
  assert.throws(() => presetSizing([contracts[0]], true), message);
  assert.throws(
    () => presetSizing([offered(contracts[0], "configured")], true),
    message,
  );
  assert.throws(
    () => presetSizing([offered(contracts[0], "missing", "0.1")], true),
    message,
  );
  assert.throws(
    () => presetSizing([offered(contracts[0], "assumed", "0.1")], true),
    message,
  );
});

// D502: the curves a backfill states defaults for are exactly the catalog's sources that state none, each once.
test("the curves without a default are each source the catalog states with none, once, with custom curves apart", () => {
  const hub = {
      kind: "native_curve",
      curve: { revision: { catalogId: "c", revisionId: "r" }, code: "hub" },
    },
    basis = {
      kind: "native_curve",
      curve: { revision: { catalogId: "c", revisionId: "r" }, code: "basis" },
    };
  const defined = {
      kind: "defined_curve",
      catalogId: "c",
      definitionId: "d",
      version: 2,
    },
    custom = { kind: "custom_curve", catalogId: "c", curveId: "u", version: 1 };
  const source = (owner, value) => ({
    owner,
    revision: value ? 1 : null,
    default: value,
    effectiveAt: null,
    knownAt: value ? "2026-01-01T00:00:00Z" : null,
  });
  const ticks = { basis: "trading_ticks", amount: null, ticks: 1 };
  const targets = [
    {
      ...contracts[0],
      shockDefault: {
        status: "missing",
        size: null,
        reason: "r",
        sources: [source(hub, null), source(basis, ticks)],
      },
    },
    {
      ...contracts[1],
      shockDefault: {
        status: "missing",
        size: null,
        reason: "r",
        sources: [source(hub, null)],
      },
    },
    {
      ...contracts[2],
      shockDefault: {
        status: "missing",
        size: null,
        reason: "r",
        sources: [source(defined, null), source(custom, null)],
      },
    },
    {
      ...contracts[3],
      shockDefault: {
        status: "configured",
        size: "0.025",
        reason: null,
        sources: [source(basis, ticks)],
      },
    },
  ];
  const missing = ownersWithoutDefault(targets);
  assert.deepEqual(missing.ticked, [hub, defined]);
  assert.deepEqual(
    missing.custom,
    [custom],
    "a custom curve needs an amount, so it is never given ticks",
  );
  assert.deepEqual(ownersWithoutDefault([targets[3]]), {
    ticked: [],
    custom: [],
  });
  assert.throws(() => ownersWithoutDefault([contracts[0]]), {
    message: "The risk catalog is inconsistent. Reload it.",
  });
});
