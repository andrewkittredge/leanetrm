using System.Text.Json;
using OpenEtrm.Api;

internal static class CrossTradeNettingNativeChecks
{
    internal static async Task Run(PreviewDatabase database, InputFrame frame, JsonElement fixture)
    {
        var store = new CrossTradeNettingStore(database);
        var selected = frame with { At = fixture.GetProperty("asOf").GetDateTimeOffset(), BusinessDate = DateOnly.Parse(fixture.Text("businessDate")) };
        var request = fixture.GetProperty("request").Deserialize<CrossNetPreviewRequest>(LifecycleNative.Json)!;
        if (fixture.TryGetProperty("read", out var read) && read.GetBoolean())
        {
            var value = await database.WithIdentity("trader", null, async (c,t) =>
            {
                if (!fixture.TryGetProperty("knownAt", out var knownAt)) return await TradingBookingRead.Run(database,c,selected,
                    (_,pinned) => store.Read(c,pinned,new(request.Context,request.Details.Id("agreementId"),1),t),t);
                var context = (await new KnowledgeResolver(database.Manifest.CatalogId).Capture(c,new(fixture.Text("businessDate"),knownAt.GetString(),"at"),t)).Context;
                await PinnedContext.BindExact(c,database.Manifest.CatalogId,context,t);
                await TradingContext.Bind(c,database.Manifest.CatalogId,selected with { ContextId=context.ContextId },context,t);
                return await store.Read(c,selected with { ContextId=context.ContextId },new(request.Context,request.Details.Id("agreementId"),1),t);
            }, default);
            Console.WriteLine("LIFECYCLE_SWAP_OUTCOME " + JsonSerializer.Serialize(value,LifecycleNative.Json));return;
        }
        var reviewed = await database.WithIdentity("trader", null, (c,t) => TradingBookingRead.Run(database,c,selected,
            (_,pinned) => store.Preview(c,pinned,request,t),t), default);
        var review = JsonSerializer.SerializeToElement(reviewed,LifecycleNative.Json);
        var command = new CrossNetCommand(request,Guid.NewGuid(),review.Text("previewHash"));
        var first = await database.WithIdentity("trader","AmendTrade", (c,t) => store.Record(c,selected,command,t),default);
        var retry = await database.WithIdentity("trader","AmendTrade", (c,t) => store.Record(c,selected,command,t),default);
        if (!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(first),JsonSerializer.SerializeToElement(retry))) throw new Exception("Group retry changed its original outcome.");
        var status = await database.WithIdentity("trader","ReadTrades", (c,t) => store.Status(c,command.OperationId,t),default);
        if (!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(first),JsonSerializer.SerializeToElement(status))) throw new Exception("Group status changed its original outcome.");
        if (request.Kind == "record")
        {
            var acknowledgement = await database.WithIdentity("trader","AmendTrade", (c,t) => store.Record(c,selected,command with { OperationId=Guid.NewGuid() },t),default);
            if (!JsonSerializer.SerializeToElement(acknowledgement,LifecycleNative.Json).GetProperty("acknowledged").GetBoolean()) throw new Exception("Fresh request duplicated observed cash.");
        }
        Console.WriteLine("LIFECYCLE_SWAP_REVIEWED " + JsonSerializer.Serialize(command,LifecycleNative.Json));
        Console.WriteLine("LIFECYCLE_SWAP_OUTCOME " + JsonSerializer.Serialize(first,LifecycleNative.Json));
        Console.WriteLine("PASS managed cross-trade preview, native commit, retained status and first-outcome recovery");
    }
}
