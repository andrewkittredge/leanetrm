using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SideSchedulePivotRequest([property: JsonRequired] TradePositionReadRequest Position, [property: JsonRequired] int? SideSlot, [property: JsonRequired] SchedulePivotSpec Pivot);

internal sealed partial class BookedScheduleReader
{
    internal async Task<object> Pivot(NpgsqlConnection connection, TradingView view, TradePositionSelection selected, SideSchedulePivotRequest request, CancellationToken ct)
    {
        var pivot = new SchedulePivot(request.Pivot, SideSchedulePivot.Dimensions, SideSchedulePivot.Measures);
        var position = await Open(connection, view, selected, ct);
        var sides = request.SideSlot is null ? position.Sides : [.. position.Sides.Where(s => s.Slot == request.SideSlot)];
        if (sides.IsEmpty) throw Error("Select an available Side or all Sides for the schedule pivot.");
        foreach (var side in sides)
            foreach (var window in side.Windows.IsEmpty ? new ScheduleReadWindow?[] { null } : side.Windows.Cast<ScheduleReadWindow?>())
            {
                var values = await position.Evaluate(side.Slot, window?.Id, ct); RequireValues(values, side, view);
                SideSchedulePivot.Add(pivot, values, side.Slot.ToString(CultureInfo.InvariantCulture), $"{side.Family} · Side {side.Slot + 1}", window?.Id, window?.Label, ct);
            }
        var result = await SchedulePivotLabels.Read(connection, pivot.Finish(), ct);
        await position.Recheck(ct); ct.ThrowIfCancellationRequested();
        return new { selected.TradeId, selected.BindingId, selected.Revision, contextId = view.Context.ContextId, snapshotId = view.CalculationFrame.Id, request.SideSlot, pivot = result };
    }
    static void RequireValues(SideScheduleSnapshot values, BookedScheduleSide side, TradingView view)
    {
        if (values.SideId != side.SideId || values.Manifest != side.Manifest || values.SnapshotId != view.CalculationFrame.Id || values.ContextId != view.Context.ContextId ||
         values.ValuationAt != view.CalculationFrame.At || values.KnownAt != SchedulePreview.ParseAt(view.Context.KnownAt))
            throw Error("The evaluated Side belongs to another exact membership, manifest, snapshot or resolved context.");
    }
}

internal static class SchedulePivotLabels
{
    internal static async Task<SchedulePivotResult> Read(NpgsqlConnection connection, SchedulePivotResult result, CancellationToken ct)
    {
        var groups = result.Groups;
        var labels = await ReferenceDisplay.Read(connection, [], ct,
         groups.Where(g => g.Currency is not null).Select(g => g.Currency!.Value).Concat(groups.Where(g => g.QuantitySpecification is not null && g.QuantityReferenceKind == ScheduleReferenceKinds.Currency).Select(g => g.QuantitySpecification!.Value)),
         groups.Where(g => g.QuantitySpecification is not null && g.QuantityReferenceKind == ScheduleReferenceKinds.Quantity).Select(g => g.QuantitySpecification!.Value));
        return result with { Groups = [.. groups.Select(g => g with { QuantityLabel = g.QuantitySpecification is { } q ? labels.Label(q, g.QuantityReferenceKind) : null, CurrencyLabel = g.Currency is { } c ? labels.Currency(c) : null })] };
    }
}

public sealed partial class TradeReads
{
    public Task<object> SideSchedulePivot(NpgsqlConnection connection, TradingView view, SideSchedulePivotRequest request, CancellationToken ct)
    {
        if (request?.Position is not { } position) throw new MarketDataException("side_schedule_inspection", "Select an exact position and financial context.");
        var selected = TradePositionSelection.From(position);
        return ReadBound(connection, view, async () => { await RequireReadTrades(connection, ct); return await scheduleReader.Pivot(connection, view, selected, request, ct); }, ct);
    }
}
