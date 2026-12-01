using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

internal static class PnlEndpointSelection
{
    // A recorded endpoint selects a session/business day, resolved at its own
    // cutoff. Working snapshots keep their explicitly chosen exact pins.
    internal static Task<TradingView> Resolve(NpgsqlConnection connection,PreviewDatabase database,InputFrame selected,
        ScheduleContext context,CancellationToken ct)
    {
        if(selected.Close is null&&selected.OriginCloseId is null)
            return Task.FromResult(TradingView.Reread(selected with{ContextId=null},context));
        if(selected.Close is not {} close||selected.OriginCloseId is null)
            throw new MarketDataException("pnl_close","A recorded endpoint requires its exact session and business day.");
        return database.TemporaryView(connection,"pnl_close_selection",async()=>
        {
            await PinnedContext.BindExact(connection,database.Manifest.CatalogId,context,ct);
            await SelectedClose.BindSession(connection,database.Manifest.CatalogId,close.Session,ct);
            await using var command=ScheduleStore.Command(connection,"SELECT security.close_in_force($1,$2,$3)",
                database.Manifest.CatalogId,close.Session,close.BusinessDate);
            var found=await command.ExecuteScalarAsync(ct);
            if(found is not Guid id)
                throw new MarketDataException("pnl_close_missing","No close was in force for this session and business day at the selected endpoint knowledge cutoff.");
            var frame=await MarketCloses.Frame(connection,database.Manifest.CatalogId,id,context.ContextId,ct);
            if(frame.Close?.Session!=close.Session||frame.BusinessDate!=close.BusinessDate)
                throw new MarketDataException("pnl_close","The resolved close differs from the selected session and business day.");
            return TradingView.Retained(frame,context);
        },ct);
    }
}
