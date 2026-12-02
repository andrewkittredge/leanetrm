import test from "node:test";
import assert from "node:assert/strict";
import {
  validateMarketNavigation,
  navigationGroups,
  navigationCategories,
  navigationCurveKind,
} from "../dist/market-navigation.js";
import { frameCatalogNote } from "../dist/frame-catalog.js";

const navigation = {
  kind: "market_navigation",
  kindsVersion: "curve_kinds_v1",
  profile: "viewer",
  context: null,
  definitionRevision: { catalogId: "catalog", revisionId: "definitions" },
  referenceRevision: { catalogId: "reference", revisionId: "revision" },
  futuresConvention: "explicit_convention",
  example: null,
  initialFrameIds: ["frame"],
  frames: [
    {
      id: "frame",
      name: "Original",
      at: "2020-12-18T16:00:00Z",
      businessDate: "2020-12-18",
    },
  ],
  curveConfigurations: [],
  curveNames: [
    { code: "future", name: "Stored futures" },
    { code: "forward", name: "Stored forwards" },
    { code: "rates", name: "Stored rates" },
  ],
  curves: [
    {
      code: "future",
      name: "Stored futures",
      marketType: "futures",
      category: { code: "gas", name: "Synthetic gas", icon: "flame" },
      kind: "market_settlement",
    },
    {
      code: "forward",
      name: "Stored forwards",
      marketType: "forwards",
      category: { code: "power", name: "Synthetic power", icon: "bolt" },
      kind: "basis_spread",
    },
    {
      code: "rates",
      name: "Stored rates",
      marketType: "rates",
      category: null,
      kind: "interest_rate",
    },
  ],
};
for (const curve of navigation.curves)
  curve.source = {
    definitionRevisionId: "definitions",
    referenceCatalogId: "reference",
    referenceRevisionId: "revision",
  };
test("navigation groups explicit server classifications without executable workspace data", () => {
  const before = JSON.stringify(navigation);
  validateMarketNavigation(navigation);
  assert.deepEqual(
    navigationGroups(navigation, "commodity", null, "all").map((g) => g.name),
    ["Gas", "Interest rates", "Power"],
  );
  assert.deepEqual(
    navigationGroups(navigation, "marketType", "gas", "futures").flatMap((g) =>
      g.curves.map((c) => c.code),
    ),
    ["future"],
  );
  assert.deepEqual(
    navigationGroups(navigation, "commodity", "gas", "forwards"),
    [],
  );
  assert.equal(JSON.stringify(navigation), before);
});
test("curves within a group follow display-name order, not code or received order", () => {
  const curve = (code, name) => ({
    code,
    name,
    marketType: "forwards",
    category: { code: "gas", name: "Synthetic gas", icon: "flame" },
  });
  // Code order, both received orders and code-unit order all differ from the collated name order.
  const curves = [
    curve("b_spread", "Regional spread"),
    curve("c_all_in", "Hub · all-in prices"),
    curve("a_hub", "Hub forwards"),
  ];
  for (const received of [curves, [...curves].reverse()])
    assert.deepEqual(
      navigationGroups(
        { ...navigation, curves: received },
        "commodity",
        null,
        "all",
      ).map((g) => [g.name, g.curves.map((c) => c.name)]),
      [["Gas", ["Hub · all-in prices", "Hub forwards", "Regional spread"]]],
    );
});
test("market filter choices follow display-name order, not code or received order", () => {
  const curve = (code, category) => ({
    code,
    name: code,
    marketType: "forwards",
    category,
  });
  const power = { code: "a_power", name: "Synthetic power" },
    ethane = { code: "z_ethane", name: "Synthetic éthane" },
    gas = { code: "m_gas", name: "Synthetic gas" };
  // Éthane collates with E but follows every ASCII letter in code-unit order.
  const curves = [
    curve("one", gas),
    curve("two", power),
    curve("three", ethane),
    curve("four", power),
  ];
  for (const received of [curves, [...curves].reverse()])
    assert.deepEqual(
      navigationCategories({ ...navigation, curves: received }),
      [
        { code: "z_ethane", name: "Éthane" },
        { code: "m_gas", name: "Gas" },
        { code: "a_power", name: "Power" },
      ],
    );
});
test("one commodity can have different labels in independently sourced reference revisions", () => {
  const future = navigation.curves[0];
  const forward = {
    ...navigation.curves[1],
    source: { ...future.source, referenceRevisionId: "later-revision" },
    category: { ...future.category, name: "Pipeline gas" },
  };
  for (const source of [
    forward.source,
    { ...future.source, referenceCatalogId: "another-catalog" },
  ]) {
    for (const curves of [
      [future, { ...forward, source }],
      [{ ...forward, source }, future],
    ]) {
      const value = validateMarketNavigation({ ...navigation, curves });
      assert.deepEqual(navigationCategories(value), [
        { code: "gas", name: "Gas / Pipeline gas" },
      ]);
      const [group] = navigationGroups(value, "commodity", "gas", "all");
      assert.equal(group.name, "Gas / Pipeline gas");
      assert.deepEqual(group.curves.map(navigationCurveKind), [
        "Pipeline gas · Forward curves",
        "Gas · Futures",
      ]);
      assert.deepEqual(
        navigationGroups(value, "commodity", "gas", "futures").map((g) => [
          g.name,
          g.curves.map((c) => c.code),
        ]),
        [["Gas / Pipeline gas", ["future"]]],
      );
    }
  }
  const sameLabel = {
    ...forward,
    category: { ...future.category, name: "Gas" },
  };
  assert.deepEqual(
    navigationCategories({ ...navigation, curves: [future, sameLabel] }),
    [{ code: "gas", name: "Gas" }],
  );
});
test("two definitions referencing the same commodity revision must agree on its label", () => {
  const future = navigation.curves[0];
  const forward = {
    ...navigation.curves[1],
    source: { ...future.source, definitionRevisionId: "another-definition" },
    category: { ...future.category, name: "Pipeline gas" },
  };
  assert.throws(
    () =>
      validateMarketNavigation({ ...navigation, curves: [future, forward] }),
    /navigation/,
  );
});
test("interest-rate curves stay apart from a commodity coded or named like them", () => {
  const value = {
    ...navigation,
    curves: [
      ...navigation.curves,
      {
        source: navigation.curves[0].source,
        code: "rate_future",
        name: "Stored rate futures",
        marketType: "futures",
        category: { code: "rates", name: "Interest rates", icon: "cube" },
        kind: "trader_mark",
      },
    ],
  };
  validateMarketNavigation(value);
  const groups = navigationGroups(value, "commodity", null, "all");
  // Equal names keep the directory's order.
  assert.deepEqual(
    groups.map((g) => [g.name, g.curves.map((c) => c.code)]),
    [
      ["Gas", ["future"]],
      ["Interest rates", ["rates"]],
      ["Interest rates", ["rate_future"]],
      ["Power", ["forward"]],
    ],
  );
  assert.equal(new Set(groups.map((g) => g.key)).size, groups.length);
  assert.deepEqual(
    navigationGroups(value, "marketType", null, "all").map((g) => [
      g.name,
      g.curves.map((c) => c.code),
    ]),
    [
      ["Forward curves", ["forward"]],
      ["Futures", ["future", "rate_future"]],
      ["Interest rates", ["rates"]],
    ],
  );
  assert.deepEqual(
    navigationCategories(value).map((c) => c.code),
    ["gas", "rates", "power"],
  );
  assert.deepEqual(
    navigationGroups(value, "commodity", "rates", "all").flatMap((g) =>
      g.curves.map((c) => c.code),
    ),
    ["rate_future"],
  );
});
test("all markets is no commodity code, so a commodity coded all can be chosen alone", () => {
  const value = {
    ...navigation,
    curves: [
      ...navigation.curves,
      {
        source: navigation.curves[0].source,
        code: "all_future",
        name: "Stored all futures",
        marketType: "futures",
        category: { code: "all", name: "Synthetic all", icon: "cube" },
        kind: "scaled",
      },
    ],
  };
  validateMarketNavigation(value);
  assert.deepEqual(
    navigationGroups(value, "commodity", "all", "all").flatMap((g) =>
      g.curves.map((c) => c.code),
    ),
    ["all_future"],
  );
  assert.deepEqual(
    navigationGroups(value, "commodity", null, "all")
      .flatMap((g) => g.curves.map((c) => c.code))
      .sort(),
    ["all_future", "forward", "future", "rates"],
  );
});
test("curve details name the commodity only for commodity curves", () => {
  const rateFuture = {
    source: navigation.curves[0].source,
    code: "rate_future",
    name: "Stored rate futures",
    marketType: "futures",
    category: { code: "rates", name: "Interest rates", icon: "cube" },
  };
  assert.deepEqual(
    [...navigation.curves, rateFuture].map(navigationCurveKind),
    [
      "Gas · Futures",
      "Power · Forward curves",
      "Interest rates",
      "Interest rates · Futures",
    ],
  );
});
test("navigation rejects missing or conflicting metadata rather than inventing a workspace", () => {
  for (const change of [
    (n) => delete n.kind,
    (n) => delete n.curveNames,
    (n) => delete n.definitionRevision,
    (n) => (n.curves[0].marketType = "unknown"),
    (n) => delete n.curves[0].category.name,
    (n) => delete n.curves[0].category.icon,
    (n) => (n.curves[0].category.icon = "barrel"),
    (n) => (n.curves[0].category = null),
    (n) =>
      (n.curves[2].category = {
        code: "rates",
        name: "Interest rates",
        icon: "cube",
      }),
    (n) => delete n.curves[2].category,
    (n) =>
      n.curves.push({
        code: "other_gas",
        name: "Stored other gas",
        marketType: "forwards",
        category: { code: "gas", name: "Other gas", icon: "flame" },
      }),
    (n) => n.curves.push(n.curves[0]),
    (n) => n.frames.push(n.frames[0]),
    (n) => n.initialFrameIds.push("missing"),
    (n) => (n.context = { effectiveOn: "2020-12-17" }),
    (n) => (n.frames[0].observationIds = []),
    (n) => delete n.curves[0].source,
    (n) => delete n.curves[0].source.referenceRevisionId,
    (n) => delete n.frames[0].businessDate,
    (n) => delete n.curves[0].kind,
    (n) => (n.curves[0].kind = "shaped"),
    (n) => (n.curves[0].kind = "toString"),
    (n) => delete n.kindsVersion,
    (n) => (n.kindsVersion = "curve_kinds_v2"),
  ]) {
    const value = structuredClone(navigation);
    change(value);
    assert.throws(() => validateMarketNavigation(value), /navigation/);
  }
  validateMarketNavigation({
    ...navigation,
    curves: [
      ...navigation.curves,
      {
        source: navigation.curves[0].source,
        code: "second_gas",
        name: "Stored second gas",
        marketType: "forwards",
        category: { code: "gas", name: "Synthetic gas", icon: "flame" },
        kind: "custom",
      },
    ],
  });
});
test("stored closes retain their origin and explicit bounded-catalog policy", () => {
  const value = structuredClone(navigation);
  value.frames[0].originCloseId = "stored-close";
  assert.throws(() => validateMarketNavigation(value), /navigation/);
  value.frameCatalog = {
    durableSelection: "exact_recorded_close_pins_v1",
    selectionPolicy: "preserved_session_plus_latest_visible_closes_v1",
    maximumFrames: 128,
    durableLimit: 108,
    hasMoreDurableCloses: true,
  };
  assert.equal(
    validateMarketNavigation(value).frames[0].originCloseId,
    "stored-close",
  );
  assert.match(frameCatalogNote(value.frameCatalog), /recent/);
  assert.match(frameCatalogNote(value.frameCatalog), /original inputs/);
  const unsupported = structuredClone(value);
  unsupported.frameCatalog.durableSelection = "infer_latest";
  assert.throws(() => validateMarketNavigation(unsupported), /navigation/);
});
test("curve editor metadata cannot invent editable native terms or omit a read-only reason", () => {
  const value = structuredClone(navigation);
  value.curveConfigurations = [
    {
      curve: "future",
      kind: "native",
      id: null,
      version: null,
      canEdit: false,
      reason: "This native definition is immutable.",
    },
    {
      curve: "rates",
      kind: "definition",
      id: "rate-definition",
      version: 2,
      canEdit: true,
      reason: null,
    },
  ];
  validateMarketNavigation(value);
  for (const change of [
    (n) => (n.curveConfigurations[0].canEdit = true),
    (n) => (n.curveConfigurations[0].reason = null),
    (n) => (n.curveConfigurations[0].id = "invented"),
    (n) => (n.curveConfigurations[1].version = null),
    (n) => (n.curveConfigurations[1].canEdit = false),
    (n) => n.curveConfigurations.push(n.curveConfigurations[0]),
  ]) {
    const invalid = structuredClone(value);
    change(invalid);
    assert.throws(() => validateMarketNavigation(invalid), /navigation/);
  }
  value.curveConfigurations[1].canEdit = false;
  value.curveConfigurations[1].reason = "Historical view is read-only.";
  assert.equal(
    validateMarketNavigation(value).curveConfigurations[1].version,
    2,
  );
});
