const protocol = "risk_report_utf8_chunks_v1",
  chunkBytes = 1024 * 1024,
  maximumBytes = 256 * chunkBytes;
const record = (v: unknown): v is Record<string, unknown> =>
  v !== null && typeof v === "object" && !Array.isArray(v);
const digest = (v: unknown): v is string =>
  typeof v === "string" && /^[a-f0-9]{64}$/.test(v);
const refused = () =>
  Error(
    "The retained risk report is incomplete or inconsistent. Reload the report.",
  );
async function hash(bytes: Uint8Array) {
  return Array.from(
    new Uint8Array(
      await crypto.subtle.digest("SHA-256", bytes as Uint8Array<ArrayBuffer>),
    ),
    (b) => b.toString(16).padStart(2, "0"),
  ).join("");
}

/** Reconstruct only a complete immutable report; never expose partial financial results. */
export async function hydrateRiskReport<T>(
  value: T,
  read: (path: string) => Promise<unknown>,
  check: () => void,
): Promise<T> {
  if (!record(value) || !Object.hasOwn(value, "resultArtifact")) return value;
  check();
  const manifest = value.resultArtifact;
  if (
    value.state !== "completed" ||
    value.result !== null ||
    typeof value.id !== "string" ||
    !Number.isInteger(value.attempt) ||
    !record(manifest) ||
    manifest.protocol !== protocol ||
    !digest(manifest.digest) ||
    !Number.isSafeInteger(manifest.bytes) ||
    (manifest.bytes as number) <= 8 * chunkBytes ||
    (manifest.bytes as number) > maximumBytes ||
    !Array.isArray(manifest.chunks) ||
    manifest.chunks.length < 1 ||
    manifest.chunks.length > 256
  )
    throw refused();
  let total = 0,
    canonical = protocol + "\n";
  for (const [i, part] of manifest.chunks.entries()) {
    if (
      !record(part) ||
      part.index !== i ||
      !Number.isInteger(part.bytes) ||
      (part.bytes as number) < 1 ||
      (part.bytes as number) > chunkBytes ||
      (i < manifest.chunks.length - 1 && part.bytes !== chunkBytes) ||
      !digest(part.sha256)
    )
      throw refused();
    total += part.bytes as number;
    canonical += `${i}:${part.bytes}:${part.sha256}\n`;
  }
  if (
    total !== manifest.bytes ||
    (await hash(new TextEncoder().encode(canonical))) !== manifest.digest
  )
    throw refused();
  check();
  const decoder = new TextDecoder("utf-8", { fatal: true }),
    text: string[] = [];
  for (const part of manifest.chunks) {
    check();
    const page = await read(
      `portfolio/risk/jobs/${encodeURIComponent(value.id)}/result/${manifest.digest}/${part.index}`,
    );
    check();
    if (
      !record(page) ||
      page.id !== value.id ||
      page.attempt !== value.attempt ||
      page.digest !== manifest.digest ||
      page.index !== part.index ||
      page.bytes !== part.bytes ||
      page.sha256 !== part.sha256 ||
      typeof page.data !== "string" ||
      page.data.length > 4 * Math.ceil(chunkBytes / 3)
    )
      throw refused();
    let bytes: Uint8Array;
    try {
      bytes = Uint8Array.from(atob(page.data), (c) => c.charCodeAt(0));
    } catch {
      throw refused();
    }
    if (bytes.length !== part.bytes || (await hash(bytes)) !== part.sha256)
      throw refused();
    check();
    text.push(decoder.decode(bytes, { stream: true }));
  }
  text.push(decoder.decode());
  check();
  const result: unknown = JSON.parse(text.join(""));
  if (!record(result)) throw refused();
  check();
  // Preserve the receipt's attached read-reference metadata and artifact identity.
  (value as Record<string, unknown>).result = result;
  return value;
}
