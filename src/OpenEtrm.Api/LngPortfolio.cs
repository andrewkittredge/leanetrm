using System.Collections.Immutable;
using System.Globalization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Lng;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed record LngPortfolioInput(PreviewData Data, InputFrame Frame, MarketSnapshot Snapshot,
    ValuationPortfolio Portfolio, ImmutableArray<PortfolioPositionEvidence> Evidence)
{
    internal ImmutableArray<SchedulePriceTerm> ActivePrices => [..Portfolio.Instruments.SelectMany(i=>i switch{
        RetainedLngInstrument legacy=>legacy.ActivePrices,RetainedCertifiedLngInstrument certified=>certified.ActivePrices,
        _=>throw new MarketDataException("lng_membership","Retain an admitted LNG instrument.")}).Distinct()];
}

// Authorized retained programs enter the same portfolio/scenario engine as financial holdings.
internal static class LngPortfolio
{
    internal static async Task<ImmutableArray<LngPortfolioInput>> Prepare(NpgsqlConnection connection,
        PreviewDatabase database, InputFrame frame, ImmutableArray<LngPosition> positions,
        ImmutableArray<(PreviewData Data, InputFrame Frame)> supplied, bool requirePinnedSources, CancellationToken ct)
    {
        if (positions.IsDefault || supplied.IsDefault || frame.ContextId is not { } contextId)
            throw Invalid("Select explicit positions and source frames under one certified calculation context.");
        if (positions.IsEmpty) return [];
        var context = PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection, contextId, ct)).Context);
        var result = ImmutableArray.CreateBuilder<LngPortfolioInput>();
        var store = new PhysicalLngStore(database);
        var retained = new RetainedScheduleStore(database);
        foreach (var group in positions.GroupBy(p => p.Definition).OrderBy(g => g.Key))
        {
            var candidates = supplied.Where(s => s.Data.DefinitionRevision.RevisionId == group.Key).ToArray();
            if (candidates.Length > 1 || candidates.Length == 0 && requirePinnedSources)
                throw Invalid("Every LNG market requires exactly one admitted source frame; retained jobs cannot select a replacement market.");
            var source = candidates.Length == 1 ? candidates[0] :
                await PhysicalMarketSelection.Lng.Read(database, connection, frame, ct, group.First().Trade);
            if (source.Data.DefinitionRevision.RevisionId != group.Key || source.Frame.At != frame.At || source.Frame.ContextId != contextId ||
                group.Any(p => p.Reference != source.Data.ReferenceRevision))
                throw Invalid("LNG holdings require their exact source/reference revisions, valuation instant and certified context.");
            var snapshot = MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame), contextId, SchedulePreview.ParseAt(context.KnownAt));
            var instruments = new Dictionary<Guid, SidedInstrument>();
            var trades = ImmutableArray.CreateBuilder<Trade>();
            var evidence = ImmutableArray.CreateBuilder<PortfolioPositionEvidence>();
            foreach (var position in group)
            {
                if (!instruments.TryGetValue(position.Binding, out var instrument))
                {
                    var terms = position.Terms(source.Frame.Id);
                    var assignment = await store.Metadata(connection, source.Data, terms.Physical, position.Head.Text("assignment_code"),
                        TradingInstant.Parse(terms.DischargeFrom!, "lng_input"), TradingInstant.Parse(terms.DischargeTo!, "lng_input"), ct);
                    var programs = await retained.LoadPrograms(connection, position.Binding, contextId, frame.At, ct);
                    instrument = PhysicalLngStore.Retain(position.Binding, terms, assignment,
                        await PhysicalLngStore.ResolveIncoterms(connection, source.Data, terms.Incoterms, ct), new(position.TotalQuantity, position.Quantity), programs);
                    instruments.Add(position.Binding, instrument);
                }
                var signs = new[] { "direction", "cash_direction" };
                if (instrument.Sides.Take(2).Where((member, slot) => member.Coefficient != ExactDecimal.Parse(position.Head.Text(signs[slot]))).Any())
                    throw Invalid("A retained instrument identity cannot be reused with different membership directions.");
                if (instrument.Currency != position.Currency || instrument.UnitQuantity.Specification != position.Quantity)
                    throw Invalid("The held quantity and currency must match the exact retained assignment.");
                var quantity = new Quantity(position.TotalQuantity, position.Quantity);
                var book = position.Book.Id("id");
                trades.Add(new(position.Trade, book, [new(position.Binding, instrument, quantity)]));
                evidence.Add(new(position.Trade, int.Parse(position.Head.Text("revision"), CultureInfo.InvariantCulture),
                    position.Binding, position.Binding, position.Binding, book, LngPositions.Measure, group.Key,
                    int.Parse(position.Head.Text("publication_order"), CultureInfo.InvariantCulture), quantity)
                {
                    TradeReference = TradingReference.Trade(position.Head),
                    InstrumentReference = TradingReference.Instrument(position.Head),
                    InstrumentType = LngPositions.Type
                });
            }
            var portfolio = ValuationPortfolio.FromTrades(trades.ToImmutable(), new(ValuationMeasure.PresentValue,
                ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted)));
            result.Add(new(source.Data, source.Frame, snapshot, portfolio, evidence.ToImmutable()));
        }
        return result.ToImmutable();
    }

    internal static async Task<ImmutableDictionary<Guid, ExactMoney>> Values(NpgsqlConnection connection,
        PreviewDatabase database, InputFrame frame, ImmutableArray<LngPosition> positions, CancellationToken ct)
    {
        var groups = await Prepare(connection, database, frame, positions, [], false, ct);
        var values = ImmutableDictionary.CreateBuilder<Guid, ExactMoney>();
        if (groups.IsEmpty) return values.ToImmutable();
        var context = PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection, frame.ContextId!.Value, ct)).Context);
        foreach (var group in groups)
        {
            var dependencies = group.Portfolio.Declare(group.Snapshot).SelectMany(c => c.Dependencies).Distinct().ToImmutableArray();
            var market = await CustomCurves.PrepareMarket(connection, database, group.Data, group.Frame, group.Snapshot,
                context, group.Portfolio.Instruments, dependencies, CustomCurves.MarketPreparation.ValuationDependencies, ct, activePrices: group.ActivePrices);
            var prepared = RiskEngine.PrepareConnected(market.Valuation, market.Bindings, [group.Portfolio], market.Authority, ct);
            var run = RiskEngine.CalculateExact(prepared, [], RiskEngine.ExactNumericalPolicy, ct, RiskDetail.Holdings);
            foreach (var value in run.Groups.Single().BasePositions) values.Add(value.BindingId, value.Value);
        }
        return values.ToImmutable();
    }

    private static MarketDataException Invalid(string message) => new("lng_market_context", message);
}
