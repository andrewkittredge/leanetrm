using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

// What the rows of one row kind add up to. A quantity or amount is totalled only where every row of the kind states one, in one unit or
// currency; otherwise the total is absent and its reason says why: missing_values or mixed_units / mixed_currencies.
public sealed record ScheduleKindTotal(string Kind, int Rows, string? Quantity, ReferenceKey? QuantitySpecification, string? QuantityReason, string? Amount, ReferenceKey? Currency, string? AmountReason)
{
    public string QuantityReferenceKind { get; init; } = ScheduleReferenceKinds.Quantity;
    public string? QuantityLabel { get; init; }
    public string? CurrencyLabel { get; init; }
}
// What every row of a Side, or of one of its delivery windows, adds up to: amounts and quantities by row kind, and the present value the
// rows show, summed over all of them. A present value that is absent says why: no_rows, missing_values or mixed_currencies.
public sealed record ScheduleInspectionTotals(int Rows, string? PresentValue, ReferenceKey? Currency, string? PresentValueReason, ImmutableArray<ScheduleKindTotal> Kinds)
{
    public string? CurrencyLabel { get; init; }
}

public abstract partial class SideScheduleSnapshot
{
    // Reads every row the way its pages show it and adds up those exact values, so a total is never another calculation of the rows.
    public ScheduleInspectionTotals Totals(CancellationToken ct = default)
    {
        var kinds = new List<KindSum>(); var value = new Sum<ReferenceKey>("mixed_currencies"); var offset = 0; int total;
        do
        {
            var page = Read(offset, SideScheduleInspection.MaximumPageSize, ct); total = page.Total;
            if (page.Offset != offset || page.Rows.IsEmpty && offset < total || offset + page.Rows.Length > total) throw new MarketDataException("side_schedule_inspection", "The Side's pages do not cover its rows exactly.");
            foreach (var row in page.Rows)
            {
                var kind = kinds.Find(k => k.Kind == row.Kind); if (kind is null) kinds.Add(kind = new(row.Kind));
                kind.Rows++; kind.Quantity.Add(row.Quantity, row.QuantitySpecification is { } unit ? (unit, row.QuantityReferenceKind) : null); kind.Amount.Add(row.Amount, row.Currency);
                value.Add(row.PresentValue, row.Currency);
            }
            offset += page.Rows.Length;
        } while (offset < total);
        return new(total, total == 0 ? null : value.Total, total == 0 ? null : value.Unit, total == 0 ? "no_rows" : value.Reason,
         [..kinds.Select(k=>new ScheduleKindTotal(k.Kind,k.Rows,k.Quantity.Total,k.Quantity.Unit?.Key,k.Quantity.Reason,k.Amount.Total,k.Amount.Unit,k.Amount.Reason)
    {QuantityReferenceKind=k.Quantity.Unit?.Kind??ScheduleReferenceKinds.Quantity})]);
    }
    sealed class KindSum(string kind)
    {
        internal string Kind => kind; internal int Rows;
        internal readonly Sum<(ReferenceKey Key, string Kind)> Quantity = new("mixed_units");
        internal readonly Sum<ReferenceKey> Amount = new("mixed_currencies");
    }
    // One exact running total in one unit. The first row without a value, or in another unit, ends it.
    sealed class Sum<TUnit>(string mixed) where TUnit : struct
    {
        OpenEtrm.Shared.Numerics.SignedRatio sum = OpenEtrm.Shared.Numerics.SignedRatio.Zero;
        internal TUnit? Unit { get; private set; }
        internal string? Reason { get; private set; }
        internal string? Total => Reason is null ? ExactNumberText.Format(sum) : null;
        internal void Add(string? value, TUnit? unit)
        {
            if (Reason is not null) return;
            if (value is null || unit is null) { Reason = "missing_values"; Unit = null; return; }
            if (Unit is { } known && !EqualityComparer<TUnit>.Default.Equals(known, unit.Value)) { Reason = mixed; Unit = null; return; }
            var (numerator, denominator) = ExactNumberText.Parse(value); sum += new OpenEtrm.Shared.Numerics.SignedRatio(numerator, denominator); Unit = unit;
        }
    }
}
