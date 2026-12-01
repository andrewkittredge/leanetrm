using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

public sealed record GasOutlookPivotScope(Guid ReferenceCatalogId, Guid ReferenceRevisionId, string Pipeline);
internal static class GasOutlookPivot
{
    internal static readonly ImmutableArray<string> Dimensions = ["side", "trade", "month", "day", "pipeline", "point"];
    internal static readonly ImmutableArray<string> Measures = ["contracted", "nominated", "submitted", "confirmed", "scheduled", "allocated", "rowCount"];
    internal static void Add(SchedulePivot pivot, GasOutlookOccurrence row, Guid binding, string reference, string pipelineName, string pointName, CancellationToken ct)
    {
        var p = row.Path; var revision = new ReferenceRevision(p.ReferenceCatalogId, p.ReferenceRevisionId);
        var dims = new Dictionary<string, SchedulePivotDimension>
        {
            ["side"] = SchedulePivot.Dimension($"{row.TradeId}:{row.Revision}:{binding}:{row.Side}", reference + " · " + row.Side),
            ["trade"] = SchedulePivot.Dimension($"{row.TradeId}:{row.Revision}", reference),
            ["month"] = SchedulePivot.Dimension(row.Day.ToString("yyyy-MM", CultureInfo.InvariantCulture)),
            ["day"] = SchedulePivot.Dimension(row.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            ["pipeline"] = SchedulePivot.Dimension(JsonSerializer.Serialize(new ReferenceKey(revision, p.Pipeline)), pipelineName),
            ["point"] = SchedulePivot.Dimension(JsonSerializer.Serialize(new ReferenceKey(revision, p.Point)), pointName)
        };
        SchedulePivotNumber Stage(GasOutlookEvidence? fact) => SchedulePivot.Number(fact?.Status == "withdrawn" ? null : fact?.Quantity, reason: fact?.Status == "withdrawn" ? "withdrawn" : "missing_values");
        pivot.Add(new(dims.ToImmutableDictionary(), "Delivery · " + p.Direction, new(revision, p.QuantityCode), ScheduleReferenceKinds.Quantity, null,
         new Dictionary<string, SchedulePivotNumber>
         {
             ["contracted"] = SchedulePivot.Number(row.ContractNumerator + "/" + row.ContractDenominator),
             ["nominated"] = Stage(row.Nominated),
             ["submitted"] = Stage(row.Submitted),
             ["confirmed"] = Stage(row.Confirmed),
             ["scheduled"] = Stage(row.Scheduled),
             ["allocated"] = Stage(row.Allocated)
         }.ToImmutableDictionary()), ct);
    }
}
