using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PpaSchedulePivotRequest([property: JsonRequired] PpaPreviewRequest Preview, [property: JsonRequired] SchedulePivotSpec Pivot);

internal sealed partial class PpaStore
{
    internal static readonly ImmutableArray<string> PivotDimensions = ["binding", "side", "month", "quantityState", "economicClass", "coverage"];
    internal Task<object> Pivot(NpgsqlConnection connection, InputFrame frame, PpaSchedulePivotRequest request, CancellationToken ct)
    {
        _ = new SchedulePivot(request.Pivot, PivotDimensions, SideSchedulePivot.Measures);
        if (request.Preview is not { DetailMonths.Length: 0 } || request.Preview.Scope != "draft" && request.Preview is not { Scope: "trades", SelectedIds.Length: 1 })
            throw PpaCompiler.Error("ppa_scope", "Pivot the complete schedule of one retained trade or one draft.");
        return Preview(connection, frame, request.Preview, ct, pivotSpec: request.Pivot);
    }
    // Period summaries retain exact sums, native row counts, state and declared clock months.
    // Folding these gives the same totals as native detail without materializing every interval again.
    internal static void PivotPeriods(SchedulePivot pivot, ValueMeasureSet measures, string binding, string bindingLabel, string side, string sideLabel, CancellationToken ct)
    {
        foreach (var period in measures.Periods)
        {
            var k = period.Key;
            var dims = new Dictionary<string, SchedulePivotDimension>
            {
                ["binding"] = SchedulePivot.Dimension(binding, bindingLabel),
                ["side"] = SchedulePivot.Dimension(side, sideLabel),
                ["month"] = SchedulePivot.Dimension(k.Month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), k.Month.ToString("MMM yyyy", CultureInfo.InvariantCulture)),
                ["quantityState"] = SchedulePivot.Dimension(k.QuantityState.ToString()),
                ["economicClass"] = SchedulePivot.Dimension(k.Class.ToString()),
                ["coverage"] = SchedulePivot.Dimension(k.Coverage.ToString())
            };
            pivot.Add(new(dims.ToImmutableDictionary(), k.Kind.ToString(), period.Quantity.Specification, ScheduleReferenceKinds.Quantity, period.Amount.Currency,
             new Dictionary<string, SchedulePivotNumber>
             {
                 ["quantity"] = SchedulePivot.Number(period.Quantity.ToExactString()),
                 ["amount"] = SchedulePivot.Number(period.Amount.ToExactString()),
                 ["presentValue"] = SchedulePivot.Number(period.PresentValue?.ToExactString(), reason: period.PresentValue is null ? "outside_present_value_measure" : null)
             }.ToImmutableDictionary())
            { Rows = checked((int)period.Rows) }, ct);
        }
    }
}
