import test from "node:test";
import assert from "node:assert/strict";
import { createHash, webcrypto } from "node:crypto";
import { hydrateRiskReport } from "../dist/risk-report-artifact.js";
globalThis.crypto ??= webcrypto;
const hash = (b) => createHash("sha256").update(b).digest("hex"),
  size = 1024 * 1024;
const report = {
  value: "9007199254740993.125",
  evidence: "δ💡".repeat(5500000),
};
const bytes = Buffer.from(JSON.stringify(report)),
  parts = [],
  pages = [];
for (let offset = 0; offset < bytes.length; offset += size) {
  const b = bytes.subarray(offset, offset + size),
    index = parts.length;
  parts.push({ index, bytes: b.length, sha256: hash(b) });
  pages.push(b.toString("base64"));
}
const manifest = {
  protocol: "risk_report_utf8_chunks_v1",
  bytes: bytes.length,
  chunks: parts,
};
manifest.digest = hash(
  manifest.protocol +
    "\n" +
    parts.map((p) => `${p.index}:${p.bytes}:${p.sha256}\n`).join(""),
);
const receipt = () => ({
  id: "11111111-1111-1111-1111-111111111111",
  attempt: 2,
  state: "completed",
  result: null,
  resultArtifact: structuredClone(manifest),
});
const page = (path, r) => {
  const index = Number(path.split("/").at(-1));
  return {
    id: r.id,
    attempt: r.attempt,
    digest: manifest.digest,
    ...parts[index],
    data: pages[index],
  };
};
test("reconstructs >30 MB exact report across UTF-8 boundaries", async () => {
  const r = receipt();
  let reads = 0;
  const result = await hydrateRiskReport(
    r,
    async (path) => {
      reads++;
      return page(path, r);
    },
    () => {},
  );
  assert.deepEqual(result.result, report);
  assert.equal(reads, parts.length);
});
for (const [name, change] of Object.entries({
  wrongJob: (p) => ({ ...p, id: "other" }),
  wrongAttempt: (p) => ({ ...p, attempt: 3 }),
  wrongManifest: (p) => ({ ...p, digest: "0".repeat(64) }),
  wrongOrder: (p) => ({ ...p, index: 1 }),
  truncated: (p) => ({ ...p, data: p.data.slice(4) }),
  corrupt: (p) => ({ ...p, data: "AAAA" + p.data.slice(4) }),
}))
  test(`refuses ${name} without exposing a partial result`, async () => {
    const r = receipt();
    await assert.rejects(
      hydrateRiskReport(
        r,
        async (path) => change(page(path, r)),
        () => {},
      ),
    );
    assert.equal(r.result, null);
  });
test("refuses missing/oversized manifests before reads", async () => {
  for (const change of [
    (m) => m.chunks.pop(),
    (m) => (m.bytes = 256 * size + 1),
    (m) => m.chunks.reverse(),
  ]) {
    const r = receipt();
    change(r.resultArtifact);
    await assert.rejects(
      hydrateRiskReport(
        r,
        async () => assert.fail("read"),
        () => {},
      ),
    );
  }
});
test("identity changes and cancellation stop reconstruction", async () => {
  const r = receipt();
  let changed = false,
    reads = 0;
  await assert.rejects(
    hydrateRiskReport(
      r,
      async (path) => {
        reads++;
        changed = true;
        return page(path, r);
      },
      () => {
        if (changed) throw Error("identity changed");
      },
    ),
    /identity changed/,
  );
  assert.equal(reads, 1);
  assert.equal(r.result, null);
});
