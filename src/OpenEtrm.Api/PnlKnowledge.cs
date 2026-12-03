using System.Text.Json.Serialization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PnlKnowledgeSelection(string Mode,string OpeningKnownAt,string ClosingKnownAt);

internal sealed record PnlKnowledgeCutoffs(string Mode,DateTimeOffset Opening,DateTimeOffset Closing);

// Admission runs before either historical context is captured. The old explicit
// shared cutoff retains its original meaning; it cannot accompany a new selection.
internal static class PnlKnowledge
{
    internal const string Original="original_endpoints_v1",Restated="restated_v1";
    internal static PnlKnowledgeCutoffs Resolve(TradingPnlRequest request)
    {
        if(request is null||(request.Knowledge is null)==(request.KnownAt is null))throw Error();
        var selected=request.Knowledge??new(Restated,request.KnownAt!,request.KnownAt!);
        if(selected.Mode is not (Original or Restated)||
            !UtcInstant.TryParse(selected.OpeningKnownAt,out var opening)||!TradingInstant.IsSupported(opening)||
            !UtcInstant.TryParse(selected.ClosingKnownAt,out var closing)||!TradingInstant.IsSupported(closing)||
            opening>closing||selected.Mode==Restated&&opening!=closing)throw Error();
        return new(selected.Mode,opening,closing);
    }
    internal static void Require(PnlKnowledgeCutoffs selected,ScheduleContext opening,ScheduleContext closing)
    {
        if(SchedulePreview.ParseAt(opening.KnownAt)!=selected.Opening||SchedulePreview.ParseAt(closing.KnownAt)!=selected.Closing)
            throw new MarketDataException("pnl_knowledge","The captured endpoint contexts differ from the request's selected knowledge cutoffs.");
    }
    private static MarketDataException Error()=>new("pnl_knowledge",
        "Select original endpoints with two nondecreasing UTC knowledge cutoffs, or restatement with one identical cutoff at both endpoints. Supply either the knowledge selection or the retained shared-cutoff field, never both.");
}
