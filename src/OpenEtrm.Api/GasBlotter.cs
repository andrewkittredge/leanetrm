using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

// Values the retained contract through the ordinary gas editors. Daily delivery
// revisions are operational facts, not a second holding or an implicit PV policy.
internal static class GasBlotter
{
    internal static async Task<GasRun> Run(NpgsqlConnection connection, PreviewDatabase database, InputFrame frame,
     ImmutableArray<Guid> books, ImmutableArray<Guid> portfolios, CancellationToken ct, TradePositionSelection? position = null) =>
     new(connection, database, frame, await GasPositions.Read(connection, database.Manifest, books, portfolios, ct, position));
    internal sealed class GasRun(NpgsqlConnection connection, PreviewDatabase database, InputFrame frame, ImmutableArray<GasPosition> positions) : IBlotterProductRun
    {
        public int Positions => positions.Length;
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation] CancellationToken ct)
        {
            await foreach (var row in BlotterPricing.Run(Prepare(ct), ct)) yield return [row];
        }
        async IAsyncEnumerable<Func<CancellationToken, JsonObject>> Prepare([EnumeratorCancellation] CancellationToken ct)
        {
            var sources = new Dictionary<Guid, (PreviewData Data, InputFrame Frame)>(); var composition = new GasCompositionStore(database);
            // The run's positions share one read of the saved custom curve versions their projections and markets qualify against.
            var savedVersions = new CustomCurves.SavedVersions(database);
            // Reuse exact ordinary graphs during this read without retaining an unbounded
            // catalog of markets. Active pricing workers keep their own immutable graph.
            var preparationScope = new CustomCurves.PreparationScope(2);
            ScheduleContext? knowledge = null;
            foreach (var position in positions)
            {
                var row = position.Holding();
                Func<CancellationToken, GasCompositionStore.BlotterValue>? calculate = null;
                try
                {
                    if (!sources.TryGetValue(position.Definition, out var source))
                    { source = await PhysicalMarketSelection.Gas.Read(database, connection, frame, ct, position.Trade); sources.Add(position.Definition, source); }
                    // A single-point trade is valued as the composition it is, from its own retained programs.
                    var execution = position.Head.GetProperty("composition").GetBoolean()
                     ? await composition.Load(connection, source.Data, source.Frame, position, ct)
                     : await composition.LoadSinglePoint(connection, source.Data, source.Frame, position.Trade, ct);
                    // The retained programs, not the valuation's outcome, select the measure: a refusing started trade keeps its own.
                    // Started compositions admit only their explicit no-discounting selection, which the label states.
                    if (execution.Started) { row["measure"] = GasPositions.LifecycleMeasure; row["measureLabel"] = GasPositions.LifecycleLabel; if (execution.Terms.Discounting == false) row["discounting"] = "undiscounted"; }
                    // The immutable knowledge coordinates belong to this admitted transaction.
                    // Each trade still reads its own terms and source authority, and publication
                    // rechecks the frame and all collected program/source evidence.
                    knowledge ??= (await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection,
                     source.Frame.ContextId ?? throw new OpenEtrm.Shared.Temporal.TemporalException("temporal_context", "Use a certified gas calculation context."), ct)).Context;
                    calculate = await composition.PrepareBlotterValue(connection, source.Data, source.Frame, execution, knowledge, savedVersions, preparationScope, ct);
                }
                catch (MarketDataException error) when (Refusal(error)) { row["unavailableReason"] = error.Code; }
                yield return cancellation =>
                {
                    if (calculate is null) return row;
                    try
                    {
                        var valuation = calculate(cancellation);
                        row["presentValue"] = valuation.PresentValue; row["unassessedDays"] = valuation.UnassessedDays; row["incomplete"] = valuation.Incomplete;
                        if (!valuation.Groups.IsEmpty) row["groups"] = System.Text.Json.JsonSerializer.SerializeToNode(valuation.Groups, RiskJobs.Json);
                        if (!valuation.SwingRights.IsDefaultOrEmpty) row["swingRights"] = System.Text.Json.JsonSerializer.SerializeToNode(valuation.SwingRights, RiskJobs.Json);
                        row["sides"] = System.Text.Json.JsonSerializer.SerializeToNode(valuation.EntryValues.Select(e => new { e.Slot, presentValue = e.Value.ToExactString(), e.UnassessedDays, e.Incomplete }), RiskJobs.Json);
                        // A started-delivery trade's headline is its labelled sum, with both components shown.
                        if (valuation.Measures is { } measures)
                        { row["unrealized"] = measures.Unrealized; row["realizedUnsettled"] = measures.RealizedUnsettled; }
                    }
                    catch (MarketDataException error) when (Refusal(error)) { row["unavailableReason"] = error.Code; }
                    return row;
                };
            }
        }
        static bool Refusal(MarketDataException error) => ValuationStatus.PositionSpecific(error) || error.Code is "gas_market_context" or "gas_delivery_lifecycle" || PhysicalLifecycle.TradeRefusal(error.Code);
    }
}
