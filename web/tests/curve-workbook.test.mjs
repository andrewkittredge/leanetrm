import test from "node:test";
import assert from "node:assert/strict";
import {
  curveWorkbook,
  rateWorkbook,
  contractPeriod,
  traceWorkbook,
} from "../dist/curve-workbook.js";
function fixture() {
  const trace = [],
    points = [];
  const dates = [
    ["2021-01-01", "2021-02-01"],
    ["2021-02-01", "2021-03-01"],
    ["2021-03-01", "2021-04-01"],
  ];
  const source = (id, curve, from, to, value) => ({
    id,
    curve,
    contractId: id,
    deliveryFrom: from,
    deliveryTo: to,
    value,
    quote: "quote",
    rule: "direct",
    use: "variable",
    source: "fixture",
    role: "trader_mark",
    inputs: [],
    multiplier: null,
    lineage: [id + "-obs"],
  });
  dates.forEach(([from, to], i) => {
    const base = source("base" + i, "base", from, to, ["3", "3.05", "3.1"][i]),
      spread = source("spread" + i, "spread", from, to, "0.1");
    const root = {
      ...source("root" + i, "target", from, to, ["21.1", "21.45", "21.8"][i]),
      rule: "scale_add",
      inputs: [
        { slot: "base", id: base.id },
        { slot: "spread", id: spread.id },
      ],
      multiplier: {
        value: "7",
        observationId: "ratio-obs",
        valueSpecification: null,
      },
      lineage: [...base.lineage, ...spread.lineage, "ratio-obs"],
    };
    trace.push(base, spread, root);
    points.push({
      contractId: root.contractId,
      deliveryFrom: from,
      deliveryTo: to,
      value: root.value,
      quote: root.quote,
      lineage: root.lineage,
    });
  });
  return { curve: "target", trace, points };
}
const names = {
  base: "Synthetic base",
  spread: "Synthetic spread",
  target: "Synthetic target",
};
const build = (result) =>
  curveWorkbook(
    result,
    () => "TST / unit",
    (code) => names[code],
  );
test("worksheet titles use the supplied stored curve names", () => {
  assert.deepEqual(
    build(fixture())
      .tables.map((t) => t.title)
      .sort(),
    Object.values(names).sort(),
  );
});
test("all contracts form one table per curve with exact unrounded prices", () => {
  const result = fixture(),
    before = JSON.stringify(result),
    book = build(result);
  assert.equal(book.tables.length, 3);
  assert.ok(book.tables.every((t) => t.rows.length === 3));
  assert.deepEqual(
    book.tables.find((t) => t.output).rows.map((r) => r.cells),
    [
      ["Jan 2021", "21.1", "7"],
      ["Feb 2021", "21.45", "7"],
      ["Mar 2021", "21.8", "7"],
    ],
  );
  assert.equal(JSON.stringify(result), before);
});
test("common rules compress connection drawing while retaining every exact row pair", () => {
  const book = build(fixture());
  assert.equal(book.connections.length, 2);
  assert.ok(book.connections.every((c) => c.uniform && c.links.length === 3));
  for (const c of book.connections)
    assert.ok(
      book.tables.find((t) => t.id === c.source).column <
        book.tables.find((t) => t.id === c.target).column,
    );
});
test("a contract-specific factor requires individual row connections", () => {
  const result = fixture();
  result.trace[8].multiplier = {
    value: "8",
    observationId: "special-ratio",
    valueSpecification: null,
  };
  result.trace[8].value = result.points[2].value = "24.9";
  const book = build(result);
  assert.ok(book.connections.every((c) => !c.uniform));
  assert.equal(book.tables.find((t) => t.output).rows[2].cells[2], "8");
});
test("same month labels cannot conceal different delivery end dates", () => {
  const result = fixture();
  result.trace[0].deliveryTo = "2021-02-02";
  const book = build(result),
    base = book.connections.find((c) => c.kind === "base");
  assert.equal(base.uniform, false);
  assert.deepEqual(base.links[0], { source: "base0", target: "root0" });
});
test("different actual source months stay as explicit row mappings", () => {
  const result = fixture();
  result.trace[2].inputs[0].id = "base1";
  result.trace[5].inputs[0].id = "base0";
  const base = build(result).connections.find((c) => c.kind === "base");
  assert.equal(base.uniform, false);
  assert.deepEqual(base.links.slice(0, 2), [
    { source: "base1", target: "root0" },
    { source: "base0", target: "root1" },
  ]);
});
test("shared source contract cannot be drawn as a bijective table mapping", () => {
  const result = fixture();
  result.trace[5].inputs[0].id = "base0";
  const base = build(result).connections.find((c) => c.kind === "base");
  assert.equal(base.uniform, false);
  assert.equal(base.links.filter((l) => l.source === "base0").length, 2);
});
test("frozen final inputs are visible and prevent common live-rule compression", () => {
  const result = fixture();
  result.trace[0].use = "frozen";
  result.trace[0].role = "final_contract_settlement";
  const book = build(result);
  assert.equal(book.tables[0].rows[0].cells[0], "Jan 2021 · Final");
  assert.ok(book.connections.every((c) => !c.uniform));
});
test("all-in prices remain one table without inferred connections", () => {
  const result = fixture();
  result.trace = result.trace
    .filter((n) => n.curve === "target")
    .map((n) => ({ ...n, rule: "direct", inputs: [], multiplier: null }));
  const book = build(result);
  assert.equal(book.tables.length, 1);
  assert.equal(book.connections.length, 0);
});
test("a missing or stale later contract fails the complete workbook", () => {
  for (const change of [
    (r) => r.trace.pop(),
    (r) => (r.points[2].value = "999"),
  ]) {
    const result = fixture();
    change(result);
    assert.throws(() => build(result), /missing or inconsistent/);
  }
});
test("rates use separate input and discount tables with exact tenor links", () => {
  const book = rateWorkbook({
    kind: "rates",
    numericalPolicy: "rate_curve_lattice30_to_even_18_v1",
    markUnitLabel: "% per year",
    convention: {
      dayCount: "Served day count",
      compounding: "Served compounding",
      interpolation: "Served interpolation",
      extrapolation: "Served extrapolation",
    },
    points: [
      {
        seriesId: "one",
        label: "1M",
        maturity: "2021-01-18",
        value: "2.5",
        mark: "2.5",
        actualDays: 31,
        discountFactor: "0.997881211127059073",
      },
    ],
  });
  assert.equal(book.tables.length, 3);
  assert.deepEqual(book.tables[2].rows[0].cells, [
    "1M",
    "0.997881211127059073",
  ]);
  assert.equal(book.tables[0].subtitle, "Annual rate (% per year)");
  assert.deepEqual(book.connections[0].links, [
    { source: "rates_one", target: "discounts_one" },
  ]);
});
test("a rate result without its stated conventions and unit has no worksheet", () =>
  assert.throws(
    () =>
      rateWorkbook({ kind: "rates", numericalPolicy: "unknown", points: [{}] }),
    /missing or inconsistent/,
  ));

test("source or publication-role differences require explicit row connections", () => {
  for (const field of ["source", "role"]) {
    const result = fixture();
    result.trace[0][field] = "different";
    assert.ok(build(result).connections.every((c) => !c.uniform));
  }
});
test("daily and partial-month contracts show exact distinguishing dates", () => {
  assert.equal(contractPeriod("2021-01-01", "2021-02-01"), "Jan 2021");
  assert.equal(contractPeriod("2021-01-03", "2021-01-04"), "Jan 3, 2021");
  assert.equal(
    contractPeriod("2021-01-03", "2021-02-01"),
    "Jan 3, 2021 – Jan 31, 2021",
  );
  assert.notEqual(
    contractPeriod("2021-01-03", "2021-01-04"),
    contractPeriod("2021-01-04", "2021-01-05"),
  );
});
test("shared-source tracing does not expand through sibling outputs to their inputs", () => {
  const links = [
    { source: "base", target: "root0" },
    { source: "spread0", target: "root0" },
    { source: "base", target: "root1" },
    { source: "spread1", target: "root1" },
  ];
  const root = traceWorkbook("root0", links);
  assert.deepEqual([...root.rows].sort(), ["base", "root0", "spread0"]);
  assert.equal(root.edges.size, 2);
  const base = traceWorkbook("base", links);
  assert.deepEqual([...base.rows].sort(), ["base", "root0", "root1"]);
  assert.equal(base.edges.size, 2);
});
test("rate worksheet convention labels come from the evaluated result", () => {
  const result = {
    kind: "rates",
    numericalPolicy: "rate_curve_lattice30_to_even_18_v1",
    markUnitLabel: "% per year",
    convention: {
      dayCount: "Served day count",
      compounding: "Served compounding",
      interpolation: "Served interpolation",
      extrapolation: "Served extrapolation",
    },
    points: [
      {
        seriesId: "one",
        label: "1M",
        maturity: "2021-01-18",
        value: "2.5",
        mark: "2.5",
        actualDays: 31,
        discountFactor: "0.997881211127059073",
      },
    ],
  };
  assert.deepEqual(
    rateWorkbook(result)
      .tables.map((t) => t.subtitle)
      .slice(1),
    ["Served day count", "Served compounding"],
  );
  assert.throws(
    () => rateWorkbook({ ...result, convention: undefined }),
    /missing or inconsistent/,
  );
});
