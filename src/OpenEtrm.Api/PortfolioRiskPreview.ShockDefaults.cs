using System.Collections.Immutable;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.Api;

// D502: each catalog target states the default size its curves give it at the catalog's close, or why it has none. A
// request still carries every size explicitly; the catalog only offers what the person may run with.
public sealed partial class PortfolioRiskPreview
{
    internal sealed record ShockDefaultSource(CurveShockOwner Owner,int? Revision,CurveShockDefault? Default,DateTimeOffset? EffectiveAt,DateTimeOffset? KnownAt);
    internal sealed record ShockDefaultOffer(string Status,string? Size,string? Reason,ImmutableArray<ShockDefaultSource> Sources);

    internal async Task<ImmutableDictionary<string,ShockDefaultOffer>> ShockDefaults(NpgsqlConnection connection,PortfolioValuation.Prepared portfolio,
        DateTimeOffset at,ImmutableArray<PortfolioRiskAxis> axes,CancellationToken ct)
    {
        if(axes.IsEmpty)return ImmutableDictionary<string,ShockDefaultOffer>.Empty;
        var stated=axes.ToDictionary(a=>a.Id,a=>ShockOwners(portfolio,a));
        var owners=stated.Values.SelectMany(o=>o).Distinct().ToImmutableArray();
        var states=(await new CurveShockDefaultStore(database).Read(connection,null,new(portfolio.Context,at,owners),ct))
            .ToDictionary(s=>s.Stated);
        return axes.ToImmutableDictionary(a=>a.Id,a=>Offer(stated[a.Id].Select(o=>states[o]),Tick(portfolio,a)));
    }

    private static ShockDefaultOffer Offer(IEnumerable<CurveShockDefaultState> states,(ExactDecimal? Tick,bool Mixed) tick)
    {
        // Two stated curves materialized from one definition version share its default.
        var owned=states.DistinctBy(s=>s.Owner).ToImmutableArray();
        var sources=owned.Select(s=>new ShockDefaultSource(s.Owner,s.Selected?.Revision,s.Selected?.Default,s.Selected?.EffectiveAt,s.Selected?.KnownAt)).ToImmutableArray();
        if(tick.Mixed&&owned.Any(s=>s.Selected?.Default.Basis==CurveShockDefault.TradingTicks))
            return new(CurveShockResolution.Invalid,null,"This target's contracts have different trading ticks, so a default in ticks gives no single size; enter a size.",sources);
        var resolution=CurveShockDefaults.Agree([..owned.Select(s=>new CurveShockSource(s.Owner,s.Selected?.Default))],tick.Tick);
        return new(resolution.Status,resolution.Size?.ToString(),resolution.Reason,sources);
    }

    // The curves that publish a target's points: for a market quote, every curve in the books' markets reading that input;
    // for a computed output, the custom curve whose recipe computes it, or the curve that builds it.
    private static ImmutableArray<CurveShockOwner> ShockOwners(PortfolioValuation.Prepared portfolio,PortfolioRiskAxis axis)
    {
        var plan=portfolio.Markets.First(m=>m.Snapshot.Definitions==axis.Market).Connected.Scenario.Plan;
        var points=axis.Points.Select(p=>plan.Points[p]).ToArray();
        IEnumerable<CurveShockOwner> owners;
        if(axis.Coordinate==CurveShockCoordinate.MarketQuote)
        {
            var inputs=points.Select(p=>((ConnectedSource)p.Expression).Input).ToHashSet();
            owners=portfolio.Markets.SelectMany(m=>m.Connected.Scenario.Plan.Points.Values)
                .Where(p=>p.Expression is ConnectedSource s&&inputs.Contains(s.Input)).Select(p=>(CurveShockOwner)new NativeCurveShockOwner(p.Key.Curve));
        }
        else owners=points.Select(p=>p.Expression is ConnectedRecipeProjection recipe?
            (CurveShockOwner)new CustomCurveShockOwner(recipe.Declaration.Identity.CatalogId,recipe.Declaration.Identity.CurveId,recipe.Declaration.Identity.Version):
            new NativeCurveShockOwner(p.Key.Curve));
        return [..owners.Distinct()];
    }

    // The trading tick of a target's quotes; a computed custom output has none, and quotes with different ticks have no one tick.
    private static (ExactDecimal? Tick,bool Mixed) Tick(PortfolioValuation.Prepared portfolio,PortfolioRiskAxis axis)
    {
        var plan=portfolio.Markets.First(m=>m.Snapshot.Definitions==axis.Market).Connected.Scenario.Plan;
        var ticks=axis.Points.Select(p=>plan.Points[p].Expression switch
            {ConnectedSource s=>(ExactDecimal?)s.Quote.TradingTick,ConnectedBuiltCurve b=>b.Quote.TradingTick,_=>null}).Distinct().ToArray();
        return ticks is [var one]?(one,false):(null,ticks.Length>1);
    }
}
