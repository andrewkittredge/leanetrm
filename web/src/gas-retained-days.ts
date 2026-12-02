// The gas days each binding of a running trade keeps when it is amended from an effective day. A binding covers a
// half-open range of gas days, null unbounded; the latest binding holds the current terms.
export type GasBinding = {
  instrumentId: string;
  coverageFrom: string | null;
  coverageTo: string | null;
};

const dayBefore = (day: string) => {
  const [y, m, d] = day.split("-").map(Number);
  return new Date(Date.UTC(y!, m! - 1, d! - 1)).toISOString().slice(0, 10);
};
function span(from: string | null, to: string | null) {
  if (from === null)
    return to === null
      ? "All gas days of these terms"
      : `Gas days before ${to}`;
  return to === null
    ? `Gas days from ${from}`
    : `Gas days from ${from} to ${dayBefore(to)}`;
}

/** One line for each binding's kept days, and, once an effective day is stated, one for the days the new terms take. */
export function retainedDays(
  bindings: readonly GasBinding[],
  effective: string,
): string[] {
  const lines = bindings.flatMap((b, i) => {
    const terms = i === bindings.length - 1 ? "current terms" : "earlier terms";
    if (!effective)
      return [
        `${span(b.coverageFrom, b.coverageTo)} · ${terms}, kept before the effective day`,
      ];
    if (b.coverageFrom !== null && b.coverageFrom >= effective) return [];
    const to =
      b.coverageTo !== null && b.coverageTo <= effective
        ? b.coverageTo
        : effective;
    return [`${span(b.coverageFrom, to)} · ${terms}, kept as booked`];
  });
  return effective
    ? [...lines, `Gas days from ${effective} · the terms stated below`]
    : lines;
}
