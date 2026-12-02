using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Trading;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SchedulePivotSpec(string Convention, ImmutableArray<string> GroupBy, ImmutableArray<string> Measures);
public sealed record SchedulePivotDimension(string Key, string Label);
public sealed record SchedulePivotNumber(string? Value, string? Reason);
public sealed record SchedulePivotRecord(ImmutableDictionary<string, SchedulePivotDimension> Dimensions, string Kind,
 ReferenceKey? QuantitySpecification, string QuantityReferenceKind, ReferenceKey? Currency, ImmutableDictionary<string, SchedulePivotNumber> Values)
{ public int Rows { get; init; } = 1; }
public sealed record SchedulePivotGroup(ImmutableDictionary<string, SchedulePivotDimension> Dimensions, string Kind,
 ReferenceKey? QuantitySpecification, string QuantityReferenceKind, ReferenceKey? Currency, int Rows, ImmutableDictionary<string, SchedulePivotNumber> Values)
{
    public string? QuantityLabel { get; init; }
    public string? CurrencyLabel { get; init; }
}
public sealed record SchedulePivotResult(SchedulePivotSpec Spec, int Rows, ImmutableArray<SchedulePivotGroup> Groups);

// Consumers supply authoritative, already scaled rows and their explicit date/state dimensions.
// Component, exact quantity type and currency are mandatory partitions. Display labels never define identity.
public sealed class SchedulePivot
{
    public const string Convention = "schedule_row_totals_v1";
    public const int MaximumRows = 1_000_000, MaximumGroups = 20_000;
    readonly SchedulePivotSpec spec;
    readonly Dictionary<string, Group> groups = new(StringComparer.Ordinal);
    int rows;
    public SchedulePivot(SchedulePivotSpec spec, IEnumerable<string> dimensions, IEnumerable<string> measures)
    {
        if (spec is null || spec.Convention != Convention || spec.GroupBy.IsDefaultOrEmpty || spec.Measures.IsDefaultOrEmpty ||
         spec.GroupBy.Distinct().Count() != spec.GroupBy.Length || spec.Measures.Distinct().Count() != spec.Measures.Length ||
         spec.GroupBy.Except(dimensions).Any() || spec.Measures.Except(measures).Any())
            throw Error("Select supported, distinct schedule dimensions and measures under the explicit schedule totals convention.");
        this.spec = spec;
    }
    public void Add(SchedulePivotRecord row, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (row.Rows < 1) throw Error("Each source contribution requires a positive native row count.");
        rows = checked(rows + row.Rows);
        if (rows > MaximumRows) throw new MarketDataException("schedule_pivot_limit", "The schedule pivot exceeds one million source rows. Select a smaller scope.");
        if (string.IsNullOrWhiteSpace(row.Kind) || spec.GroupBy.Any(d => !row.Dimensions.TryGetValue(d, out var v) || string.IsNullOrEmpty(v.Key) || string.IsNullOrEmpty(v.Label)))
            throw Error("Every selected dimension requires an explicit identity and label.");
        var key = JsonSerializer.Serialize(new { dimensions = spec.GroupBy.Select(d => row.Dimensions[d].Key), row.Kind, row.QuantitySpecification, row.QuantityReferenceKind, row.Currency });
        if (!groups.TryGetValue(key, out var group))
        {
            if (groups.Count >= MaximumGroups) throw new MarketDataException("schedule_pivot_limit", "The schedule pivot exceeds 20,000 groups. Choose fewer dimensions or a smaller scope.");
            groups.Add(key, group = new(row, spec));
        }
        group.Count = checked(group.Count + row.Rows);
        foreach (var measure in spec.Measures.Where(m => m != "rowCount"))
        {
            if (!row.Values.TryGetValue(measure, out var value)) throw Error("Every source row must state each selected measure or why it is unavailable.");
            group.Values[measure].Add(value);
        }
    }
    public SchedulePivotResult Finish() => new(spec, rows, [..groups.Values.Select(g=>new SchedulePivotGroup(
  spec.GroupBy.ToImmutableDictionary(d=>d,d=>g.Row.Dimensions[d]),g.Row.Kind,g.Row.QuantitySpecification,g.Row.QuantityReferenceKind,g.Row.Currency,g.Count,
  spec.Measures.ToImmutableDictionary(m=>m,m=>m=="rowCount"?new SchedulePivotNumber(g.Count.ToString(CultureInfo.InvariantCulture),null):g.Values[m].Result)))]);
    sealed class Group(SchedulePivotRecord row, SchedulePivotSpec spec)
    {
        internal SchedulePivotRecord Row => row;
        internal int Count;
        internal readonly Dictionary<string, Sum> Values = spec.Measures.Where(m => m != "rowCount").ToDictionary(m => m, _ => new Sum());
    }
    sealed class Sum
    {
        SignedRatio sum = SignedRatio.Zero; string? reason;
        internal void Add(SchedulePivotNumber number)
        {
            if (number.Value is null) { reason ??= number.Reason ?? "missing_values"; return; }
            if (number.Reason is not null) throw Error("A schedule measure cannot be both present and unavailable.");
            var (n, d) = ExactNumberText.Parse(number.Value); sum += new SignedRatio(n, d);
        }
        internal SchedulePivotNumber Result => new(reason is null ? ExactNumberText.Format(sum) : null, reason);
    }
    public static SchedulePivotDimension Dimension(string? key, string? label = null) => key is null ? new("absent", "Not applicable") : new("value:" + key, label ?? key);
    public static SchedulePivotNumber Number(string? value, bool unitKnown = true, string? reason = null) =>
     value is null ? new(null, reason ?? "missing_values") : unitKnown ? new(value, null) : new(null, "missing_unit");
    static MarketDataException Error(string message) => new("schedule_pivot", message);
}
