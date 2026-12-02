using System.Collections.Immutable;
using System.Globalization;

namespace OpenEtrm.MarketData.Trading;

public static class SideSchedulePivot
{
    public static readonly ImmutableArray<string> Dimensions = ["side", "window", "operatingDay", "operatingMonth", "quantityState", "delivery", "cash", "coverage"];
    public static readonly ImmutableArray<string> Measures = ["quantity", "amount", "presentValue", "rowCount"];
    public static void Add(SchedulePivot pivot, SideScheduleSnapshot snapshot, string side, string sideLabel, string? window, string? windowLabel, CancellationToken ct)
    {
        int offset = 0; int? total = null;
        do
        {
            ct.ThrowIfCancellationRequested(); var page = snapshot.Read(offset, SideScheduleInspection.MaximumPageSize, ct);
            if (page.Offset != offset || page.Total < 0 || total is { } known && known != page.Total || page.Rows.IsEmpty && offset < page.Total || offset + page.Rows.Length > page.Total)
                throw new MarketDataException("side_schedule_inspection", "The Side's pages do not cover its rows exactly.");
            total = page.Total;
            foreach (var row in page.Rows)
            {
                // Operating month belongs only to an explicitly supplied operating date. No UTC/local clock is guessed.
                var dimensions = new Dictionary<string, SchedulePivotDimension>
                {
                    ["side"] = SchedulePivot.Dimension(side, sideLabel),
                    ["window"] = SchedulePivot.Dimension(window, windowLabel),
                    ["operatingDay"] = SchedulePivot.Dimension(row.OperatingDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    ["operatingMonth"] = SchedulePivot.Dimension(row.OperatingDate?.ToString("yyyy-MM", CultureInfo.InvariantCulture)),
                    ["quantityState"] = SchedulePivot.Dimension(row.QuantityState),
                    ["delivery"] = SchedulePivot.Dimension(row.Lifecycle.Delivery),
                    ["cash"] = SchedulePivot.Dimension(row.Lifecycle.Cash),
                    ["coverage"] = SchedulePivot.Dimension(row.Lifecycle.Coverage)
                };
                pivot.Add(new(dimensions.ToImmutableDictionary(), row.Kind, row.QuantitySpecification, row.QuantityReferenceKind, row.Currency,
                 new Dictionary<string, SchedulePivotNumber>
                 {
                     ["quantity"] = SchedulePivot.Number(row.Quantity, row.QuantitySpecification is not null),
                     ["amount"] = SchedulePivot.Number(row.Amount, row.Currency is not null),
                     ["presentValue"] = SchedulePivot.Number(row.PresentValue, row.Currency is not null, row.Lifecycle.UnavailableReason)
                 }.ToImmutableDictionary()), ct);
            }
            offset += page.Rows.Length;
        } while (offset < total);
    }
}
