using System.Collections.Immutable;
using System.Globalization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.Api;

// D502: the size the curves that publish a shocked coordinate give it by default at a context, or why they give none. The
// risk catalog offers these sizes to a person, who still states every size a request runs with (D502); a close policy that
// selects curve defaults sizes its factors by them and refuses when any factor has none (D506).
internal static class CurveShockSizing
{
    internal sealed record ShockDefaultSource(CurveShockOwner Owner, int? Revision, CurveShockDefault? Default, DateTimeOffset? EffectiveAt, DateTimeOffset? KnownAt);
    internal sealed record ShockDefaultOffer(string Status, string? Size, string? Reason, ImmutableArray<ShockDefaultSource> Sources);

    internal static async Task<ImmutableDictionary<string, ShockDefaultOffer>> Offers(PreviewDatabase database, NpgsqlConnection connection,
        PortfolioValuation.Prepared portfolio, DateTimeOffset at, ImmutableArray<PortfolioRiskAxis> axes, CancellationToken ct)
    {
        if (axes.IsEmpty) return ImmutableDictionary<string, ShockDefaultOffer>.Empty;
        var stated = axes.ToDictionary(a => a.Id, a => Owners(portfolio, a));
        var owners = stated.Values.SelectMany(o => o).Distinct().ToImmutableArray();
        var states = (await new CurveShockDefaultStore(database).Read(connection, null, new(portfolio.Context, at, owners), ct))
            .ToDictionary(s => s.Stated);
        return axes.ToImmutableDictionary(a => a.Id, a => Offer(stated[a.Id].Select(o => states[o]), Tick(portfolio, a)));
    }

    private static ShockDefaultOffer Offer(IEnumerable<CurveShockDefaultState> states, (ExactDecimal? Tick, bool Mixed) tick)
    {
        // Two stated curves materialized from one definition version share its default.
        var owned = states.DistinctBy(s => s.Owner).ToImmutableArray();
        var sources = owned.Select(s => new ShockDefaultSource(s.Owner, s.Selected?.Revision, s.Selected?.Default, s.Selected?.EffectiveAt, s.Selected?.KnownAt)).ToImmutableArray();
        if (tick.Mixed && owned.Any(s => s.Selected?.Default.Basis == CurveShockDefault.TradingTicks))
            return new(CurveShockResolution.Invalid, null, "This target's contracts have different trading ticks, so a default in ticks gives no single size; enter a size.", sources);
        var resolution = CurveShockDefaults.Agree([.. owned.Select(s => new CurveShockSource(s.Owner, s.Selected?.Default))], tick.Tick);
        return new(resolution.Status, resolution.Size?.ToString(), resolution.Reason, sources);
    }

    // The curves that publish a target's points: for a market quote, every curve in the books' markets reading that input;
    // for a computed output, the custom curve whose recipe computes it, or the curve that builds it.
    internal static ImmutableArray<CurveShockOwner> Owners(PortfolioValuation.Prepared portfolio, PortfolioRiskAxis axis)
    {
        var plan = portfolio.Markets.First(m => m.Snapshot.Definitions == axis.Market).Connected.Scenario.Plan;
        var points = axis.Points.Select(p => plan.Points[p]).ToArray();
        IEnumerable<CurveShockOwner> owners;
        if (axis.Coordinate == CurveShockCoordinate.MarketQuote)
        {
            var inputs = points.Select(p => ((ConnectedSource)p.Expression).Input).ToHashSet();
            owners = portfolio.Markets.SelectMany(m => m.Connected.Scenario.Plan.Points.Values)
                .Where(p => p.Expression is ConnectedSource s && inputs.Contains(s.Input)).Select(p => (CurveShockOwner)new NativeCurveShockOwner(p.Key.Curve));
        }
        else owners = points.Select(p => p.Expression is ConnectedRecipeProjection recipe ?
            (CurveShockOwner)new CustomCurveShockOwner(recipe.Declaration.Identity.CatalogId, recipe.Declaration.Identity.CurveId, recipe.Declaration.Identity.Version) :
            new NativeCurveShockOwner(p.Key.Curve));
        return [.. owners.Distinct()];
    }

    // The trading tick of a target's quotes; a computed custom output has none, and quotes with different ticks have no one tick.
    private static (ExactDecimal? Tick, bool Mixed) Tick(PortfolioValuation.Prepared portfolio, PortfolioRiskAxis axis)
    {
        var plan = portfolio.Markets.First(m => m.Snapshot.Definitions == axis.Market).Connected.Scenario.Plan;
        var ticks = axis.Points.Select(p => plan.Points[p].Expression switch
            { ConnectedSource s => (ExactDecimal?)s.Quote.TradingTick, ConnectedBuiltCurve b => b.Quote.TradingTick, _ => null }).Distinct().ToArray();
        return ticks is [var one] ? (one, false) : (null, ticks.Length > 1);
    }

    /// <summary>The symmetric bump of each factor a close prices from, under its policy: a number of the factor's trading ticks,
    /// or the default shock its curves give it at the close's context. A factor without one refuses the close, naming every such
    /// factor, so the close never runs with a size nobody stated.</summary>
    internal static async Task<ImmutableArray<PortfolioCurveBump>> CloseBumps(PreviewDatabase database, NpgsqlConnection connection,
        PortfolioValuation.Prepared prepared, DateTimeOffset at, PortfolioValuationPolicy policy, CancellationToken ct)
    {
        var axes = prepared.Factors.Select(factor => CurveRiskAxes.Quote(prepared, factor, ct)).ToImmutableArray();
        if (policy.BumpBasis == PortfolioValuation.TradingTickBasis)
            return [..prepared.Factors.Select((factor,i)=>new PortfolioCurveBump(axes[i],
                factor.TradingTick*ExactDecimal.Parse(policy.BumpTicks!.Value.ToString(CultureInfo.InvariantCulture))))];
        var offers = await Offers(database, connection, prepared, at, axes, ct);
        var unsized = axes.Where(axis => offers[axis.Id].Status != CurveShockResolution.Configured)
            .Select(axis => $"{axis.Label} ({Unsized(offers[axis.Id])})").ToArray();
        if (unsized.Length > 0)
            throw new MarketDataException("close_risk_shock_defaults",
                $"{unsized.Length} factor{(unsized.Length == 1 ? " has" : "s have")} no single curve default shock at this close: {string.Join("; ", unsized.Take(50))}" +
                (unsized.Length > 50 ? $"; and {unsized.Length - 50} more" : "") + ". Record their curves' defaults, or select a number of trading ticks.");
        return [.. axes.Select(axis => new PortfolioCurveBump(axis, ExactDecimal.Parse(offers[axis.Id].Size!)))];
    }
    // Why a close cannot size a factor, in the close's terms: it takes no entered size.
    private static string Unsized(ShockDefaultOffer offer) => offer.Status switch
    {
        CurveShockResolution.Missing => offer.Sources.All(s => s.Default is null) ? "its curve has no default" : "not every curve publishing it has a default",
        CurveShockResolution.Conflict => "its curves' defaults give different sizes",
        _ => "its curves state ticks but it has no single trading tick"
    };
}
