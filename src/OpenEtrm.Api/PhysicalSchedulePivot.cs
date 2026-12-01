using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PhysicalSchedulePivotRequest([property: JsonRequired] TradePositionReadRequest Position, [property: JsonRequired] string SelectionPolicy, [property: JsonRequired] SchedulePivotSpec Pivot);

internal static class PhysicalSchedulePivot
{
    internal static readonly ImmutableArray<string> Dimensions = ["side", "day", "month", "location", "sourceStatus"];
    internal static SchedulePivotResult Read(PhysicalDeliveryView view, SchedulePivotSpec spec, CancellationToken ct)
    {
        var pivot = new SchedulePivot(spec, Dimensions, ["contractual", "selected", "rowCount", .. view.Tracks.Select(t => t.Code)]);
        foreach (var row in view.Rows)
        {
            var day = DateWorkspace.Date(row.Period);
            var dims = new Dictionary<string, SchedulePivotDimension>
            {
                ["side"] = SchedulePivot.Dimension(row.Origin.Slot.ToString(CultureInfo.InvariantCulture), row.SideCode),
                ["day"] = SchedulePivot.Dimension(row.Period),
                ["month"] = SchedulePivot.Dimension(day.ToString("yyyy-MM", CultureInfo.InvariantCulture)),
                ["location"] = SchedulePivot.Dimension(JsonSerializer.Serialize(row.Location), row.LocationLabel),
                ["sourceStatus"] = SchedulePivot.Dimension(row.SourceStatus)
            };
            var values = new Dictionary<string, SchedulePivotNumber> { ["contractual"] = SchedulePivot.Number(row.Contractual), ["selected"] = SchedulePivot.Number(row.Selected) };
            foreach (var track in view.Tracks) { var head = row.Heads.SingleOrDefault(h => h.Kind == track.Code); values[track.Code] = SchedulePivot.Number(head?.Status == "withdrawn" ? null : head?.Quantity, reason: head?.Status == "withdrawn" ? "withdrawn" : "missing_values"); }
            // Physical volumes remain separate by direction; summing them must not invent net flow.
            pivot.Add(new(dims.ToImmutableDictionary(), "Delivery · " + row.Direction, row.QuantitySpecification, ScheduleReferenceKinds.Quantity, null, values.ToImmutableDictionary()), ct);
        }
        var result = pivot.Finish(); return result with { Groups = [.. result.Groups.Select(g => g with { QuantityLabel = view.Rows.First(r => r.QuantitySpecification == g.QuantitySpecification).Unit })] };
    }
}

public sealed partial class TradeReads
{
    public Task<object> PhysicalSchedulePivot(NpgsqlConnection c, TradingView view, PhysicalSchedulePivotRequest request, CancellationToken ct)
    {
        if (request?.Position is not { } p) throw new MarketDataException("position_request", "Select an exact physical position.");
        var selected = TradePositionSelection.From(p);
        return ReadBound(c, view, async () =>
        {
            await RequireReadTrades(c, ct); PhysicalDeliveryView delivery;
            switch (selected.InstrumentType)
            {
                case "physical_gas":
                    if (request.SelectionPolicy != "operational_projection_v1") throw new MarketDataException("schedule_pivot", "Select the explicit operational projection policy.");
                    var source = await new GasDailyQuantities(database).Select(c, view.CalculationFrame, selected.TradeId, request.SelectionPolicy, false, ct, binding: selected.BindingId);
                    if (source.Header.Number("revision").ToString() != selected.Revision.ToString(CultureInfo.InvariantCulture)) throw new MarketDataException("position_revision", "Refresh the physical position before pivoting its schedule.");
                    delivery = await PhysicalDeliveryViews.Gas(c, selected.TradeId, source, view.CalculationFrame, request.SelectionPolicy, ct); break;
                case "physical_crude":
                    if (request.SelectionPolicy != "contractual_schedule_v1") throw new MarketDataException("schedule_pivot", "Select the explicit contractual schedule policy.");
                    delivery = await CrudeDelivery(c, view, (await CrudePositions.Read(c, database.Manifest, [], [], ct, selected)).Single(), ct); break;
                case "physical_lng":
                    if (request.SelectionPolicy != "contractual_schedule_v1") throw new MarketDataException("schedule_pivot", "Select the explicit contractual schedule policy.");
                    delivery = await LngDelivery(c, view, (await LngPositions.Read(c, database.Manifest, [], [], ct, selected)).Single(), ct); break;
                default: throw new MarketDataException("side_schedule_capability", "This position has no supported physical delivery table.");
            }
            return new { delivery, pivot = OpenEtrm.Api.PhysicalSchedulePivot.Read(delivery, request.Pivot, ct) };
        }, ct);
    }
}
