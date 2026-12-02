using System.Text.Json;
using OpenEtrm.Api;

internal static class PnlCloseSelectionChecks
{
    internal static async Task Run(string path)
    {
        var root=Environment.GetEnvironmentVariable("OPENETRM_PREVIEW_ROOT")??throw new Exception("Use the isolated preview runner.");
        await using var database=new PreviewDatabase(root);
        using var json=JsonDocument.Parse(File.ReadAllText(path));var fixture=json.RootElement;
        await database.WithIdentity("risk","RunScenario",async(connection,ct)=>
        {
            var resolver=new KnowledgeResolver(database.Manifest.CatalogId);
            var old=(await resolver.Capture(connection,new(fixture.Text("day"),fixture.Text("originalKnownAt"),"at"),ct)).Context;
            var later=(await resolver.Capture(connection,new(fixture.Text("day"),fixture.Text("restatedKnownAt"),"at"),ct)).Context;
            var selected=await database.TemporaryView(connection,"pnl_selected_close",async()=>
            {
                await PinnedContext.BindExact(connection,database.Manifest.CatalogId,later,ct);
                return await MarketCloses.Frame(connection,database.Manifest.CatalogId,fixture.Id("latest"),later.ContextId,ct);
            },ct);
            var original=await PnlEndpointSelection.Resolve(connection,database,selected,old,ct);
            var restated=await PnlEndpointSelection.Resolve(connection,database,selected,later,ct);
            if(original.Frame.OriginCloseId!=fixture.Id("original")||restated.Frame.OriginCloseId!=fixture.Id("latest")||
                original.Context.KnownAt!=old.KnownAt||restated.Context.KnownAt!=later.KnownAt||
                original.Frame.Close?.Session!=selected.Close?.Session||original.Frame.BusinessDate!=selected.BusinessDate)
                throw new Exception("Each endpoint must resolve the close in force for its selected session/day at its own knowledge cutoff.");
            return true;
        },CancellationToken.None);
        Console.WriteLine("PASS native P&L close selection: original cutoff selects the prior in-force close; restatement selects its replacement with exact retained contexts.");
    }
}
