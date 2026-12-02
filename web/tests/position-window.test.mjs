import test from "node:test";
import assert from "node:assert/strict";
import {
  positionWindowRequest,
  positionWindowUrl,
  readPositionWindowUrl,
  openPositionWindow,
  positionWindowNames,
} from "../dist/position-window-selection.js";
import { readSelectedPosition } from "../dist/position-facts.js";

const selection = {
  snapshotId: "10000000-0000-0000-0000-000000000001",
  context: {
    contextId: "20000000-0000-0000-0000-000000000002",
    effectiveOn: "2031-03-12",
    knownAt: "2031-03-12T18:45:00.1234560Z",
  },
  asOf: "2031-03-12T16:00:00+00:00",
  tradeId: "30000000-0000-0000-0000-000000000003",
  bindingId: "40000000-0000-0000-0000-000000000004",
  revision: 2,
  instrumentType: "ppa",
  zone: "America/Chicago",
  example: "baseline",
  lifecycle: "read_only",
};

test("a separate trade window always reads the exact retained selection, without recapturing current knowledge", () => {
  assert.deepEqual(positionWindowRequest(selection), {
    context: {
      snapshotId: selection.snapshotId,
      convention: "trading_workspace_v1",
      knowledgeMode: "retained",
      contextId: selection.context.contextId,
    },
    tradeId: selection.tradeId,
    bindingId: selection.bindingId,
    revision: 2,
    instrumentType: "ppa",
  });
});
test("gas windows retain their instrument binding and exact context like other positions", () => {
  for (const instrumentType of [
    "physical_gas",
    "physical_gas_transport",
    "physical_gas_park_loan",
    "physical_gas_park_custody",
  ]) {
    const gas = { ...selection, instrumentType };
    assert.deepEqual(
      readPositionWindowUrl(positionWindowUrl("https://example.invalid/", gas)),
      gas,
    );
    assert.deepEqual(positionWindowRequest(gas), {
      ...positionWindowRequest(selection),
      instrumentType,
    });
  }
});
test("a Transport window preserves an explicit business date independently of the UTC valuation date", () => {
  const transport = {
    ...selection,
    instrumentType: "physical_gas_transport",
    revision: 1,
    context: { ...selection.context, effectiveOn: "2020-12-20" },
    asOf: "2020-12-19T23:00:00Z",
  };
  assert.deepEqual(
    readPositionWindowUrl(
      positionWindowUrl("https://example.invalid/", transport),
    ),
    transport,
  );
  assert.deepEqual(positionWindowRequest(transport), {
    context: {
      snapshotId: transport.snapshotId,
      convention: "trading_workspace_v1",
      knowledgeMode: "retained",
      contextId: transport.context.contextId,
    },
    tradeId: transport.tradeId,
    bindingId: transport.bindingId,
    revision: 1,
    instrumentType: "physical_gas_transport",
  });
});
test("opening requests a separate popup without an opener, and a null browser result never becomes a false blocked warning", () => {
  const calls = [];
  assert.doesNotThrow(() =>
    openPositionWindow("https://example.invalid/", selection, (...args) => {
      calls.push(args);
      return null;
    }),
  );
  assert.equal(calls.length, 1);
  assert.equal(calls[0][1], "_blank");
  for (const feature of ["popup=yes", "noopener", "noreferrer"])
    assert.ok(calls[0][2].split(",").includes(feature));
  assert.deepEqual(readPositionWindowUrl(calls[0][0]), selection);
});

test("separate-window references round-trip in the fragment without credentials, opener state or a current-context fallback", () => {
  const url = positionWindowUrl(
      "https://example.invalid/app?example=exchange",
      selection,
    ),
    parsed = new URL(url);
  assert.equal(parsed.pathname, "/position.html");
  assert.equal(parsed.search, "");
  assert.equal(parsed.username, "");
  assert.equal(parsed.password, "");
  assert.deepEqual(readPositionWindowUrl(url), selection);
  assert.equal(new URLSearchParams(parsed.hash.slice(1)).has("csrf"), false);
  const tagged = {
    ...selection,
    viewId: "55e91fd1-726f-42f1-8328-112a74c6574b",
  };
  assert.deepEqual(
    readPositionWindowUrl(positionWindowUrl(url, tagged)),
    tagged,
  );
  assert.throws(() => readPositionWindowUrl(url + "&view=invalid"));
  assert.throws(() =>
    readPositionWindowUrl(
      positionWindowUrl(url, tagged) + "&view=" + tagged.viewId,
    ),
  );
});
test("malformed, duplicate or missing window context refuses explicitly", () => {
  const base = positionWindowUrl("https://example.invalid/", selection);
  for (const change of [
    (u) => (u.hash += "&context=" + selection.context.contextId),
    (u) => (u.hash = u.hash.replace("type=ppa", "type=unknown")),
    (u) => (u.hash = u.hash.replace("revision=2", "revision=0")),
    (u) =>
      (u.hash = u.hash.replace(
        "snapshot=" + selection.snapshotId,
        "snapshot=",
      )),
    (u) => (u.hash += "&knowledgeMode=current"),
    (u) => (u.search = "?context=current"),
    (u) =>
      (u.hash = u.hash.replace("zone=America%2FChicago", "zone=not-a-zone")),
    (u) =>
      (u.hash = u.hash.replace("effective=2031-03-12", "effective=2031-3-13")),
  ]) {
    const url = new URL(base);
    change(url);
    assert.throws(
      () => readPositionWindowUrl(url.href),
      /exact position and retained market context/,
    );
  }
});
test("the value in a separate window must match its exact binding, revision, type and all retained context coordinates", () => {
  const value = {
    context: selection.context,
    asOf: selection.asOf,
    holding: {
      tradeId: selection.tradeId,
      bindingId: selection.bindingId,
      revision: "2",
      instrumentType: "ppa",
    },
  };
  assert.equal(
    readSelectedPosition(value, selection.context, selection.asOf, selection),
    value,
  );
  for (const changed of [
    {
      ...value,
      context: { ...value.context, knownAt: "2031-03-12T18:46:00Z" },
    },
    { ...value, asOf: "2031-03-12T17:00:00Z" },
    ...[
      { bindingId: selection.tradeId },
      { revision: "3" },
      { instrumentType: "future" },
    ].map((change) => ({ ...value, holding: { ...value.holding, ...change } })),
  ])
    assert.throws(
      () =>
        readSelectedPosition(
          changed,
          selection.context,
          selection.asOf,
          selection,
        ),
      /does not match/,
    );
});
test("market labels must be returned explicitly by the authorized retained read, with no code-name fallback", () => {
  const names = [{ code: "synthetic_curve", name: "Synthetic energy curve" }];
  assert.equal(positionWindowNames(names), names);
  for (const value of [
    undefined,
    null,
    {},
    [{ code: "synthetic_curve" }],
    [{ code: "synthetic_curve", name: "" }],
    [{ code: 4, name: "Synthetic" }],
  ])
    assert.throws(() => positionWindowNames(value), /authorized market names/);
});

test("physical crude popouts retain exact common position references", () => {
  const crude = { ...selection, instrumentType: "physical_crude" };
  assert.deepEqual(
    readPositionWindowUrl(positionWindowUrl("https://example.invalid/", crude)),
    crude,
  );
  assert.equal(positionWindowRequest(crude).instrumentType, "physical_crude");
});

test("a window states whether its opener was working data that may record option lifecycle events, and nothing else is read as that", () => {
  const working = {
    ...selection,
    instrumentType: "futures_option",
    lifecycle: "working",
  };
  assert.deepEqual(
    readPositionWindowUrl(
      positionWindowUrl("https://example.invalid/", working),
    ),
    working,
  );
  const base = new URL(positionWindowUrl("https://example.invalid/", working));
  for (const change of [
    (u) => (u.hash = u.hash.replace("lifecycle=working", "lifecycle=current")),
    (u) => (u.hash = u.hash.replace("&lifecycle=working", "")),
  ]) {
    const url = new URL(base);
    change(url);
    assert.throws(
      () => readPositionWindowUrl(url.href),
      /exact position and retained market context/,
    );
  }
});

test("detached schedule views admit pivot reads while continuing to refuse writes", async () => {
  const { readFile } = await import("node:fs/promises");
  const source = await readFile(
    new URL("../src/position-window.ts", import.meta.url),
    "utf8",
  );
  const expression = source.match(
    /const operations = (new Set\(\[.*?\]\));/s,
  )[1];
  const operations = Function("return " + expression)();
  for (const path of ["trading/side-schedules/pivot", "ppa/schedules/pivot"])
    assert.ok(
      operations.has(path),
      path + " is a read needed by the schedule view",
    );
  for (const path of ["ppa/book", "gas/operations/record", "trading/amend"])
    assert.equal(operations.has(path), false);
});
