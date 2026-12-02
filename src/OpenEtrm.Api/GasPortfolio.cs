using System.Collections.Immutable;
using System.Globalization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

// Measure: started-delivery trades and older programs are separate groups, each under its own measure code.
internal sealed record GasPortfolioInput(PreviewData Data, InputFrame Frame, MarketSnapshot Snapshot,
 ValuationPortfolio Portfolio, ImmutableArray<PortfolioPositionEvidence> Evidence, string Measure)
{
    internal ImmutableArray<(RetainedGasInstrument Instrument, PhysicalCashState State)> ExerciseHoldings { get; init; } = [];
    // The other bindings of shared swing periods, whose Sides a held binding prices its peers' days with (D508).
    internal ImmutableArray<RetainedGasInstrument> SwingPeers { get; init; } = [];

    // Base PV qualifies the held group's price scope, publication and compatibility with recorded payments.
    internal int QualifyExercise(CurveBuild market, CancellationToken ct)
    {
        foreach (var (instrument, state) in ExerciseHoldings)
            _ = instrument.PV(instrument.PrepareValuation(market, market, Portfolio.Setup.Discounting!, state, ct));
        return ExerciseHoldings.Length;
    }
    internal ImmutableArray<SchedulePriceTerm> ActivePrices => [.. Portfolio.Instruments.Cast<RetainedGasInstrument>().Concat(SwingPeers).SelectMany(i => i.ActivePrices).Distinct()];
}

// Persistence supplies retained programs; pricing and factor discovery remain instrument operations.
internal static class GasPortfolio
{
    internal static async Task<ImmutableArray<GasPortfolioInput>> Prepare(NpgsqlConnection connection, PreviewDatabase database,
     InputFrame frame, ImmutableArray<GasPosition> positions, ImmutableArray<(PreviewData Data, InputFrame Frame)> supplied,
     bool requirePinnedSources, CancellationToken ct)
    {
        if (positions.IsDefault || supplied.IsDefault || frame.ContextId is not { } contextId)
            throw Invalid("Select explicit held positions and market frames under a retained context.");
        if (positions.IsEmpty) return [];
        var context = PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection, contextId, ct)).Context);
        var store = new GasCompositionStore(database); var result = ImmutableArray.CreateBuilder<GasPortfolioInput>();
        foreach (var group in positions.GroupBy(p => p.Definition).OrderBy(g => g.Key))
        {
            var source = await PhysicalMarketSelection.Gas.PortfolioSource(database, connection, frame, group.Key,
                [.. group.Select(p => p.Reference)], supplied, requirePinnedSources, ct);
            var snapshot = MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame), contextId, SchedulePreview.ParseAt(context.KnownAt));
            var held = new List<(string Measure, Trade Trade, PortfolioPositionEvidence Evidence)>();
            // Each binding of a trade holds its own rights over the days it governs (D500).
            var exercises = new Dictionary<MeasureBinding, (RetainedGasInstrument Instrument, PhysicalCashState State)>();
            var states = ImmutableDictionary.CreateBuilder<MeasureBinding, IBindingValuationState>();
            var accounting = ImmutableDictionary.CreateBuilder<MeasureBinding, BindingAccountingFacts>();
            foreach (var position in group)
            {
                var execution = position.Head.GetProperty("composition").GetBoolean()
                 ? await store.Load(connection, source.Data, source.Frame, position, ct)
                 : await store.LoadSinglePoint(connection, source.Data, source.Frame, position.Trade, ct);
                var instrument = execution.Instrument([.. execution.Programs.SelectMany(p => BookedScheduleLookups.Dated(source.Data, p.Program)).Distinct()]);
                if (instrument.Id != position.Binding || instrument.Currency != position.Currency || instrument.UnitQuantity.Specification != position.Quantity ||
                 execution.Quantity != ExactDecimal.Parse(position.Head.Text("quantity")))
                    throw Invalid("Held quantity, currency and instrument must match the retained gas programs.");
                var quantity = new Quantity(execution.Quantity, position.Quantity); var book = position.Book.Id("id");
                // An older program has no lifecycle state to hold the days a binding governs.
                if (execution.Coverage is not null && !execution.Started) throw Invalid("A binding that governs part of its instrument requires the started-delivery lifecycle.");
                // A started-delivery trade is valued with its recorded cash; older programs keep their own refusals.
                if (execution.Started)
                {
                    var state = await store.WithSwingPeers(connection, source.Data, source.Frame, execution,
                     await GasCashPaymentStore.Read(connection, database, execution, book, quantity, GasCashPaymentStore.LatestKnownRevision, snapshot.ValuationAt, ct), snapshot.ValuationAt, ct);
                    states.Add(new(position.Trade, position.Binding), state);
                    if (!execution.SwingRights.IsEmpty || instrument.Members.Any(member => member.Balance is not null))
                        accounting.Add(new(position.Trade, position.Binding), await GasCashPaymentStore.Accounting(connection, database.Manifest.CatalogId, state, snapshot, ct));
                    if (!execution.Rights.IsEmpty || !execution.SwingRights.IsEmpty)
                    {
                        instrument = await new CurveMarkStore(database.Manifest.CatalogId).Bind(connection, instrument, snapshot, state, ct);
                        exercises.Add(new(position.Trade, position.Binding), (instrument, state));
                    }
                }
                var measure = execution.Started ? GasPositions.LifecycleMeasure : GasPositions.Measure;
                held.Add((measure, new(position.Trade, book, [new(position.Binding, instrument, quantity)]), new(position.Trade, int.Parse(position.Head.Text("revision"), CultureInfo.InvariantCulture), position.Binding,
                 instrument.Id, instrument.Id, book, measure, group.Key, int.Parse(position.Head.Text("publication_order"), CultureInfo.InvariantCulture), quantity)
                { TradeReference = TradingReference.Trade(position.Head), InstrumentReference = TradingReference.Instrument(position.Head), InstrumentType = GasPositions.Type }));
            }
            // Both admitted gas profiles explicitly select no discounting; each measure code is its own portfolio group.
            foreach (var measured in held.GroupBy(h => h.Measure).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                // A trade with several bindings is one trade holding each of them.
                var portfolio = ValuationPortfolio.FromTrades([..measured.GroupBy(h=>h.Trade.Id).Select(g=>g.Count()==1?g.First().Trade:
      new Trade(g.Key,g.First().Trade.BookId,[..g.SelectMany(h=>h.Trade.Instruments)]))], new(ValuationMeasure.PresentValue,
                 ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted))
      {
          BindingStates = states.Where(s => measured.Any(h => h.Trade.Id == s.Key.TradeId)).ToImmutableDictionary(),
          AccountingFacts = accounting.Where(s => measured.Any(h => h.Trade.Id == s.Key.TradeId)).ToImmutableDictionary()
      });
                result.Add(new(source.Data, source.Frame, snapshot, portfolio, [.. measured.Select(h => h.Evidence)], measured.Key)
                {
                    ExerciseHoldings = [.. exercises.Where(e => measured.Any(h => h.Trade.Id == e.Key.TradeId)).Select(e => e.Value)],
                    SwingPeers = [.. states.Where(s => measured.Any(h => h.Trade.Id == s.Key.TradeId)).Select(s => s.Value).OfType<PhysicalCashState>().SelectMany(s => s.SwingPeers).Select(p => p.Instrument)]
                });
            }
        }
        return result.ToImmutable();
    }
    private static MarketDataException Invalid(string message) => new("gas_market_context", message);
}
