using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesReadRequest(Guid SnapshotId, string? Convention, string? KnowledgeMode, Guid? ContextId = null);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesBookRequest(Guid OperationId, Guid SnapshotId, Guid BookId, string? Curve, Guid ContractId,
    string? Lots, string? ExecutionPrice, string? ExecutedAt, string? Convention, string? KnowledgeMode, Guid? TraderId = null, int? TraderRevision = null, string? Memo = null, string? TradeDate = null, Guid? LegalEntityId = null, int? LegalEntityRevision = null, Guid? CounterpartyId = null, int? CounterpartyRevision = null,
    Guid? ClearingBrokerId = null, int? ClearingBrokerRevision = null, Guid? ExecutingBrokerId = null, int? ExecutingBrokerRevision = null, string? PositionEffect = null,
    [property: System.Text.Json.Serialization.JsonRequired] Guid DefinitionRevisionId = default);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesStatusRequest(Guid OperationId);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesBlotterView(string? Mode, ImmutableArray<Guid> BookIds, ImmutableArray<Guid> PortfolioIds,
    ImmutableArray<string> GroupBy, ImmutableArray<string> Measures, string? PivotConvention, string? PriceNumericalPolicy = null);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesBlotterRequest(FuturesReadRequest Context, FuturesBlotterView View);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record TradingWorkspaceRequest(FuturesReadRequest Context, FuturesBlotterView View, string? BookingCatalog = null, ImmutableArray<FuturesBlotterView> Summaries = default, bool Progressive = false);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record TradingWorkspaceStreamRequest(FuturesReadRequest Context, FuturesBlotterView View, string? BookingCatalog = null, ImmutableArray<FuturesBlotterView> Summaries = default);

public sealed partial class FuturesStore(PreviewDatabase database)
{
    private PreviewManifest manifest => database.Manifest;
    private static MarketDataException Error(string code, string message) => new(code, message);
    public static void Convention(string? value)
    { if (!FuturesMarketBinding.Supported(value)) throw Error("futures_convention", "Choose the supported fixed-total cash futures convention explicitly."); }
    private static string Text(string? value) => !string.IsNullOrWhiteSpace(value) ? value : throw Error("futures_input", "Supply all booking fields explicitly.");
    private static string Instant(DateTimeOffset at) => at.ToString("O", CultureInfo.InvariantCulture);
    private static string Date(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static JsonElement One(IEnumerable<JsonElement> rows) => rows.SingleOrDefault() is var row && row.ValueKind != JsonValueKind.Undefined ?
        row : throw Error("futures_definition", "The exact futures reference is unavailable.");
    public static FuturesMarketBinding Binding(PreviewData data, string curve, Guid contractId, Guid id, string implementation)
    {
        var c = One(data.DefinitionRows("curves", "code", curve));
        if (c.Text("rule") != "direct" ||
            !data.HasCurveMember(curve, contractId))
            throw Error("futures_definition", "Select an exact dated member of a directly observed futures curve.");
        var contract = data.ContractRows(contractId).SingleOrDefault() ?? throw Error("futures_definition", "Select a retained futures contract.");
        if (contract.Kind != ContractKind.Future || contract.FuturesSeries is not { } key) throw Error("futures_definition", "The selected member is not a future.");
        var series = One(data.ReferenceRows("futures_series", "code", key.Code));
        var product = One(data.ReferenceRows("futures_products", "code", series.Text("product_code")));
        var eligibleFrom = data.ExecutionPolicies.Resolve(product, series, c, implementation);
        if (product.Text("location_code") != c.Text("location_code") || product.Text("commodity_code") != c.Text("commodity_code"))
            throw Error("futures_definition", "The selected futures curve must preserve the exact product commodity and location.");
        var quote = data.QuoteRows(c.Text("quote_code")).Single();
        return data.Model.BindFutures(id, new(new(contract.Key.Revision, curve), contract.Key), product.Text("settlement_method"), implementation, eligibleFrom);
    }
    // A priced contract can remain inspectable even without an executable trading window.
    internal static bool OpenForBooking(PreviewData data, string curve, Guid contractId, DateTimeOffset at)
    {
        try
        {
            var binding = Binding(data, curve, contractId, contractId, data.FuturesConvention);
            return ContractEligibility.At(binding.TradingWindow, at) == EligibilityState.Eligible;
        }
        catch (MarketDataException) { return false; }
    }
    public Task<ImmutableArray<JsonElement>> Books(NpgsqlConnection connection, CancellationToken ct) =>
        BookScope.Read(connection, manifest.CatalogId, ct);

    // The books, booking actor and party versions a booking chooses from.
    internal sealed record BookingDirectory(ImmutableArray<JsonElement> Books, JsonElement BookingActor,
        ImmutableArray<TradeParties.Choice> LegalEntities, ImmutableArray<TradeParties.Choice> Counterparties);
    internal static async Task<BookingDirectory> ReadBookingDirectory(NpgsqlConnection connection, Guid catalog, CancellationToken ct) =>
        new(await BookScope.Read(connection, catalog, ct), await TradeAnnotations.Actor(connection, catalog, ct),
            await TradeParties.Catalog(connection, catalog, true, ct), await TradeParties.Catalog(connection, catalog, false, ct));
    private Task<BookingDirectory> ReadBookingDirectory(NpgsqlConnection connection, CancellationToken ct) => ReadBookingDirectory(connection, manifest.CatalogId, ct);

    public async Task<object> Directory(NpgsqlConnection connection, CancellationToken ct)
    {
        var directory = await ReadBookingDirectory(connection, ct);
        return new { kind = "directory", directory.Books, directory.BookingActor, directory.LegalEntities, directory.Counterparties, convention = manifest.FuturesConvention };
    }

    public Task<object> Catalog(NpgsqlConnection connection, PreviewData data, InputFrame frame, CancellationToken ct) =>
        Catalog(connection, data, frame, ReferenceReadScope.DefinitionClosure, ct);

    internal async Task<object> Catalog(NpgsqlConnection connection, PreviewData data, InputFrame frame, ReferenceReadScope referenceScope, CancellationToken ct)
    {
        var choices = ImmutableArray.CreateBuilder<object>(); var unavailable = ImmutableArray.CreateBuilder<object>();
        foreach (var source in await MarketInputSelection.ReadCatalogueTerms(database, connection, ct, frame.Time.Date, referenceScope))
        {
            var codes = source.Members.Where(m => m.Kind == "curve").Select(m => m.Code).ToHashSet(StringComparer.Ordinal);
            if (!source.Data.Contracts.Any(c => c.Kind == ContractKind.Future && codes.Any(code => source.Data.HasCurveMember(code, c.Key.Id)))) continue;
            try
            {
                var inputs = await MarketInputSelection.Resolve(database, connection, frame, source.Source, [(data, frame)], false, ct, referenceScope: referenceScope);
                choices.AddRange(Contracts(inputs.Data, inputs.Frame, codes, await IndexDisplayNames.Read(connection, IndexDisplayNames.Keys(inputs.Data), ct)));
            }
            catch (MarketDataException error) when (error.Code == "market_inputs_missing")
            { unavailable.Add(new { source.Source.DefinitionRevisionId, reason = error.Code }); }
        }
        var directory = await ReadBookingDirectory(connection, ct);
        return new
        {
            kind = "priced_contracts",
            directory.Books,
            directory.BookingActor,
            directory.LegalEntities,
            directory.Counterparties,
            contracts = choices.ToImmutable(),
            unavailable = unavailable.ToImmutable(),
            convention = manifest.FuturesConvention
        };
    }
    private ImmutableArray<object> Contracts(PreviewData data, InputFrame frame, IReadOnlySet<string> codes, IndexDisplayNames names)
    {
        var contracts = data.Definitions["curve_members"].Where(m => codes.Contains(m.Text("curve_code")) && frame.CurveContracts.TryGetValue(m.Text("curve_code"), out var selected) && selected.Contains(m.Id("contract_id")) && data.ContractRows(m.Id("contract_id")).Any(c => c.Kind == ContractKind.Future))
            .Select(m => Binding(data, m.Text("curve_code"), m.Id("contract_id"), m.Id("contract_id"), manifest.FuturesConvention))
            .Where(s => ContractEligibility.At(s.TradingWindow, frame.At) == EligibilityState.Eligible).OrderBy(s => s.Contract.DeliveryFrom).ToArray();
        var prices = contracts.Length == 0 ? null : data.Model.Build(data.Snapshot(frame), contracts.Select(s => s.Market).ToImmutableArray()).Values.ToLookup(v => v.Request);
        return [..contracts.Select(s=>
        {
            var series=One(data.ReferenceRows("futures_series","code",s.Series.Key.Code));
            var product=One(data.ReferenceRows("futures_products","code",series.Text("product_code")));
            var commodity=One(data.ReferenceRows("commodities","code",product.Text("commodity_code")));
            var exchange=One(data.ReferenceRows("exchanges","code",product.Text("exchange_code")));
            var quantity=One(data.ReferenceRows("quantity_specifications","code",s.Quote.Quantity.Code));
            var unit=One(data.ReferenceRows("units","code",quantity.Text("unit_code")));
            var currency=One(data.ReferenceRows("currencies","code",s.Quote.Currency.Code));
            var source=data.ReferenceRows("sources","code",product.Text("code")).SingleOrDefault();
            var selectedCurve=One(data.DefinitionRows("curves","code",s.Market.Curve.Code));
            var priceSource=One(data.ReferenceRows("sources","code",selectedCurve.Text("direct_source_code")));
            var firstMilestone=One(data.ReferenceRows("futures_milestones","series_code",series.Text("code")).Where(v=>v.Text("milestone")=="first_trading"));
            var index=data.ReferenceRows("futures_product_terms","product_code",product.Text("code")).SingleOrDefault();
            var indexCode=s.Series.BasisSettlement?.Index.Code??(index.ValueKind==JsonValueKind.Undefined?null:index.OptionalText("index_code"));
            return (object)new {indexName=indexCode is null?null:names.Name(data.ReferenceRevision,indexCode),benchmarkName=s.Series.BasisSettlement is {} basis?One(data.ReferenceRows("futures_series","code",basis.BenchmarkSeries.Code)).Text("series_label"):null,definitionRevisionId=data.DefinitionRevision.RevisionId,quoteKind=s.Quote.Kind==QuoteKind.Basis?"basis":"outright",basisSettlement=s.Series.BasisSettlement,sourceUrl=source.ValueKind==JsonValueKind.Undefined?null:source.Text("locator"),index=s.Series.BasisSettlement?.Index.Code??(index.ValueKind==JsonValueKind.Undefined?null:index.OptionalText("index_code")),
                eligibilityNote="Execution eligibility is a selected application policy, separate from the exchange first-trading fact.",
                firstTradingDate=firstMilestone.OptionalText("business_date"),priceRole=selectedCurve.Text("direct_role"),
                priceSource=new{code=priceSource.Text("code"),kind=priceSource.Text("kind"),locator=priceSource.Text("locator")},
                id=s.Contract.Key.Id,instrumentId=s.Instrument.Id,curve=s.Market.Curve.Code,name=product.Text("name"),commodity=commodity.Text("code"),commodityName=commodity.Text("name"),exchange=exchange.Text("code"),exchangeName=exchange.Text("name"),product=product.Text("code"),deliveryFrom=Date(s.Contract.DeliveryFrom),deliveryTo=Date(s.Contract.DeliveryTo),
                firstTrading=s.Series.FirstTradingAt is {} first?Instant(first):null,eligibleFrom=Instant(s.EligibleFrom),lastTrading=Instant(s.Contract.Expiry),contractSize=s.LotSize.Amount.ToString(),nominalSize=s.Series.ContractSize.ToString(),nominalUnit=One(data.ReferenceRows("units","code",product.Text("lot_unit_code"))).Text("symbol"),lotFactor=s.Series.LotResolution?.Factor.ToString(),lotResolution=s.Series.LotResolution?.Implementation,
                unit=unit.Text("symbol"),currency=currency.Text("display_code"),quoteMultiplier=s.Quote.Multiplier.ToString(),tick=s.Quote.TradingTick.ToString(),
                clearingIncrement=s.Quote.ClearingIncrement.ToString(),minimumPrice=s.Quote.Minimum.ToString(),maximumPrice=s.Quote.Maximum.ToString(),
                contract=s.Contract.Key,series=s.Series.Key,quote=s.Quote.Key,lotQuantity=s.Series.LotQuantity,
                priceUnit=new {s.Quote.Currency,s.Quote.Quantity,multiplier=s.Quote.Multiplier.ToString()},
                lotBasis=product.Text("lot_basis"),settlementMethod=s.SettlementMethod,mark=prices![s.Market].Single().Price.Value.ToString(),priceAsOf=Instant(frame.At)};
        })];
    }
    public async Task<object> Holdings(NpgsqlConnection connection, PreviewData data, InputFrame frame, CancellationToken ct)
        => await Holdings(connection, data, frame, null, ct);
    public Task<object> Blotter(NpgsqlConnection connection, PreviewData data, InputFrame frame, FuturesBlotterView view, CancellationToken ct)
        => Holdings(connection, data, frame, view ?? throw Error("blotter_view", "Supply an explicit blotter view."), ct);
    internal Task<object> Position(NpgsqlConnection connection, PreviewData data, InputFrame frame, TradePositionSelection selected, CancellationToken ct)
        => Holdings(connection, data, frame, null, ct, selected);
    private async Task<object> Holdings(NpgsqlConnection connection, PreviewData data, InputFrame frame, FuturesBlotterView? view, CancellationToken ct, TradePositionSelection? selected = null)
        => Price(await Scope(connection, data, frame, view, ct, selected));
    // The Blotter's futures: the positions in scope, read before any is valued, then valued together as one unit, since the shared
    // D220 build isolates position-specific failures across all of them at once.
    internal async Task<FuturesBlotterRun> BlotterRun(NpgsqlConnection connection, PreviewData data, InputFrame frame, FuturesBlotterView view, CancellationToken ct)
        => new(this, await Scope(connection, data, frame, view ?? throw Error("blotter_view", "Supply an explicit blotter view."), ct));
    internal sealed class FuturesBlotterRun(FuturesStore store, HeldScope scope) : IBlotterProductRun
    {
        public int Positions { get; } = scope.Resolved.Trades.Sum(t => t.Instruments.Length);
        // Known once Units completes.
        internal int EvaluatedContracts { get; private set; }
        internal JsonNode? Totals { get; private set; }
        public async IAsyncEnumerable<ImmutableArray<JsonObject>> Units([EnumeratorCancellation] CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var priced = JsonSerializer.SerializeToNode(store.Price(scope), TradingBlotter.Json)!.AsObject();
            EvaluatedContracts = priced["evaluatedContracts"]!.GetValue<int>(); Totals = priced["totals"];
            ImmutableArray<JsonObject> rows = [.. priced["holdings"]!.AsArray().Select(n => n!.DeepClone().AsObject())];
            if (!rows.IsEmpty) yield return rows;
        }
    }
    // A futures read's books, view and held trades, before any is valued.
    internal sealed record HeldScope(ImmutableArray<JsonElement> Books, FuturesBlotterView? View, ImmutableArray<BlotterDimension> Dimensions,
        ImmutableArray<BlotterMeasure> Measures, ResolvedTrades Resolved)
    {
        internal ImmutableDictionary<Guid, (PreviewData Data, InputFrame Frame)> Inputs { get; init; } = ImmutableDictionary<Guid, (PreviewData, InputFrame)>.Empty;
        // Each held trade's commission line (D496), beside its execution P&L.
        internal ImmutableDictionary<Guid, CommissionLines.Line> Commissions { get; init; } = ImmutableDictionary<Guid, CommissionLines.Line>.Empty;
    }
    internal async Task<ImmutableDictionary<Guid, (PreviewData Data, InputFrame Frame)>> Inputs(NpgsqlConnection connection,
        InputFrame frame, ResolvedTrades resolved, ImmutableArray<(PreviewData Data, InputFrame Frame)> supplied, bool requirePinned, CancellationToken ct)
    {
        var inputs = ImmutableDictionary.CreateBuilder<Guid, (PreviewData Data, InputFrame Frame)>();
        foreach (var source in resolved.Sources.OrderBy(p => p.Key))
            inputs.Add(source.Key, await MarketInputSelection.Resolve(database, connection, frame,
                new(source.Key, source.Value.ReferenceRevision.CatalogId, source.Value.ReferenceRevision.RevisionId), supplied, requirePinned, ct));
        return inputs.ToImmutable();
    }
    internal static ImmutableArray<Trade> InSource(IEnumerable<Trade> trades, DefinitionRevision source) =>
        [..trades.Select(t=>(Trade:t,Instruments:t.Instruments.Where(p=>FuturesExecution.Require(p).MarketBinding.Contract.Key.Revision==source).ToImmutableArray()))
            .Where(t=>!t.Instruments.IsEmpty).Select(t=>new Trade(t.Trade.Id,t.Trade.BookId,t.Instruments,t.Trade.Booking))];
    private async Task<HeldScope> Scope(NpgsqlConnection connection, PreviewData data, InputFrame frame, FuturesBlotterView? view, CancellationToken ct, TradePositionSelection? selected = null)
    {
        var books = await Books(connection, ct);
        var dimensions = ImmutableArray<BlotterDimension>.Empty; var measures = ImmutableArray<BlotterMeasure>.Empty;
        if (view is not null)
        {
            if (view.Mode is not ("trades" or "pivot") || view.BookIds.IsDefault || view.PortfolioIds.IsDefault || view.GroupBy.IsDefault || view.Measures.IsDefault ||
                view.BookIds.Distinct().Count() != view.BookIds.Length || view.PortfolioIds.Distinct().Count() != view.PortfolioIds.Length ||
                view.BookIds.Any(id => !books.Any(b => b.Id("id") == id)) || view.PortfolioIds.Any(id => !books.Any(b => b.Id("portfolio_id") == id)))
                throw Error("blotter_view", "Choose an explicit view and available exact books/portfolios.");
            dimensions = view.GroupBy.Select(s => s switch { "portfolio" => BlotterDimension.Portfolio, "book" => BlotterDimension.Book, "market" => BlotterDimension.Market, "contract" => BlotterDimension.Contract, _ => throw Error("blotter_view", "Unsupported grouping.") }).ToImmutableArray();
            measures = view.Measures.Select(s => s switch { "tradeCount" => BlotterMeasure.TradeCount, "lots" => BlotterMeasure.Lots, "quantity" => BlotterMeasure.Quantity, "executionPnl" => BlotterMeasure.ExecutionPnl, _ => throw Error("blotter_view", "Unsupported measure.") }).ToImmutableArray();
            if (view.Mode == "pivot") FuturesBlotter.Validate(dimensions, measures, view.PivotConvention ?? "");
            else if (dimensions.Length != 0 || measures.Length != 0 || view.PivotConvention is not null) throw Error("blotter_view", "Trade rows do not select pivot rules.");
        }
        var resolved = await ReadTrades(connection, data, books, view?.BookIds ?? [], view?.PortfolioIds ?? [], ct, selected);
        // Reporting keeps authorized booked terms even when this recorded close omits their source.
        // Risk and retained execution still require every source through the strict Inputs operation.
        var covered = frame.OriginCloseId is not null && frame.SourceInputs is { } matrix
            ? resolved with { Sources = resolved.Sources.RemoveRange(resolved.Sources.Keys.Where(id => !matrix.ContainsKey(id))) } : resolved;
        var commissions = await CommissionLines.Read(connection, manifest.CatalogId, data, frame,
            [.. resolved.Rows.Select(r => (Trade: r.Id("trade_id"), Revision: int.Parse(r.Text("revision"), CultureInfo.InvariantCulture))).Distinct()], ct);
        return new(books, view, dimensions, measures, resolved) { Inputs = await Inputs(connection, frame, covered, [(data, frame)], false, ct), Commissions = commissions };
    }
    private object Price(HeldScope scope)
    {
        var (books, view, dimensions, measures, resolved) = scope;
        var rows = resolved.Rows; var trades = resolved.Trades;
        var unvalued = ImmutableDictionary.CreateBuilder<CurveRequest, string>();
        foreach (var market in trades.SelectMany(t => t.Instruments.Select(p => FuturesExecution.Require(p).MarketBinding.Market))
            .Where(m => !scope.Inputs.ContainsKey(m.Curve.Revision.RevisionId)).Distinct())
            unvalued.Add(market, "market_inputs_missing");
        var priced = new Dictionary<(Guid TradeId, Guid BindingId), FuturesHolding>(); var evaluated = 0;
        foreach (var source in scope.Inputs.Values)
        {
            var sourceTrades = InSource(trades, source.Data.DefinitionRevision);
            var snapshot = source.Data.Snapshot(source.Frame);
            var qualified = ValuationStatus.BuildValued(held => source.Data.Model.Build(snapshot, held),
                sourceTrades.SelectMany(t => t.Instruments.Select(p => FuturesExecution.Require(p).MarketBinding.Market)).Distinct().ToImmutableArray());
            foreach (var failure in qualified.Unvalued) unvalued.Add(failure.Key, failure.Value);
            bool Valued(TradeInstrument position) => !qualified.Unvalued.ContainsKey(FuturesExecution.Require(position).MarketBinding.Market);
            if (qualified.Build is not { } build) continue;
            evaluated += build.Evaluations.Length;
            foreach (var holding in FuturesHoldings.Price([..sourceTrades.Where(t=>t.Instruments.Any(Valued))
                .Select(t=>t.Instruments.All(Valued)?t:new Trade(t.Id,t.BookId,[..t.Instruments.Where(Valued)],t.Booking))], snapshot, build, manifest.FuturesConvention))
                priced.Add((holding.TradeId, holding.BindingId), holding);
        }
        PreviewData Source(DefinitionRevision revision) => resolved.Sources[revision.RevisionId];
        PreviewData References(ReferenceRevision revision) => resolved.Sources.Values.FirstOrDefault(d => d.ReferenceRevision == revision)
            ?? throw Error("reference_pin_mismatch", "The holding requires its exact reference inputs.");
        // Every held binding in trade order, with its valuation or the reason the close cannot value it (D220).
        var positions = trades.SelectMany(t => t.Instruments.Select(p =>
        {
            var execution = FuturesExecution.Require(p);
            return (Trade: t, Position: p, Execution: execution, Holding: priced.GetValueOrDefault((t.Id, p.Id)), Reason: unvalued.GetValueOrDefault(execution.MarketBinding.Market));
        })).ToImmutableArray();
        string Name(Guid id) => books.Single(b => b.Id("id") == id).Text("name");
        Guid Portfolio(Guid book) => books.Single(b => b.Id("id") == book).Id("portfolio_id");
        string Currency(ReferenceKey key) => One(References(key.Revision).References["currencies"].Where(c => c.Text("code") == key.Code)).Text("display_code");
        string Unit(ReferenceKey key)
        {
            var quantity = One(References(key.Revision).References["quantity_specifications"].Where(q => q.Text("code") == key.Code));
            return One(References(key.Revision).References["units"].Where(u => u.Text("code") == quantity.Text("unit_code"))).Text("symbol");
        }
        var groups = view?.Mode == "pivot" ? FuturesBlotter.Pivot([.. positions.Where(p => p.Holding is not null).Select(p => new FuturesBlotterEntry(Portfolio(p.Trade.BookId), p.Holding!))],
            [.. positions.Where(p => p.Reason is not null).Select(p => new UnvaluedFuturesEntry(Portfolio(p.Trade.BookId), p.Trade.Id, p.Trade.BookId, p.Position))],
            dimensions, measures, view.PivotConvention!) : ImmutableArray<FuturesBlotterGroup>.Empty;
        return new
        {
            view,
            pivotNumericalPolicy = CurveModel.NumericalPolicy,
            groups = groups.Select(g => new
            {
                portfolioId = g.Key.PortfolioId,
                portfolio = g.Key.PortfolioId is { } portfolio ? books.First(b => b.Id("portfolio_id") == portfolio).Text("portfolio") : null,
                bookId = g.Key.BookId,
                book = g.Key.BookId is { } book ? Name(book) : null,
                market = g.Key.Market?.Code,
                contractId = g.Key.Contract?.Id,
                deliveryFrom = g.Key.Contract is { } contract ? Date(Source(contract.Revision).Contracts.Single(c => c.Key == contract).DeliveryFrom) : null,
                deliveryTo = g.Key.Contract is { } endContract ? Date(Source(endContract.Revision).Contracts.Single(c => c.Key == endContract).DeliveryTo) : null,
                tradeCount = g.TradeCount,
                lots = g.Lots?.ToString(),
                quantity = g.Quantity?.Amount.ToString(),
                executionPnl = g.ExecutionPnl?.Amount.ToString(),
                quantitySpecification = g.Key.Quantity,
                unit = Unit(g.Key.Quantity),
                currencyReference = g.Key.Currency,
                currency = Currency(g.Key.Currency),
                unvaluedPositions = g.UnvaluedPositions
            }).ToArray(),
            convention = manifest.FuturesConvention,
            evaluatedContracts = evaluated,
            holdings = positions.Select(p =>
            {
                var row = rows.Single(r => r.Id("trade_id") == p.Trade.Id && r.Id("binding_id") == p.Position.Id); var side = p.Execution.MarketBinding;
                return new
                {
                    booking = TradeParties.State(manifest.CatalogId, row),
                    bookingFacts = TradeAnnotations.Facts(row),
                    traderId = row.Id("booker_id"),
                    trader = row.Text("booker_name"),
                    traderCode = row.Text("booker_login"),
                    memo = row.OptionalText("memo"),
                    tradeId = p.Trade.Id,
                    tradeReference = TradingReference.Trade(row),
                    instrumentReference = TradingReference.Instrument(row),
                    revision = row.Number("revision").ToString(),
                    revisionEffectiveAt = row.Text("revision_effective_at"),
                    bookId = p.Trade.BookId,
                    book = Name(p.Trade.BookId),
                    portfolioId = Portfolio(p.Trade.BookId),
                    portfolio = books.Single(b => b.Id("id") == p.Trade.BookId).Text("portfolio"),
                    definitionRevisionId = side.Contract.Key.Revision.RevisionId,
                    quantitySpecification = p.Position.Quantity.Specification,
                    currencyReference = side.Quote.Currency,
                    priceUnitReference = new { side.Quote.Currency, side.Quote.Quantity, multiplier = side.Quote.Multiplier.ToString() },
                    priceUnitLabel = PreviewData.PriceUnitLabel(Currency(side.Quote.Currency), Unit(side.Quote.Quantity), side.Quote.Multiplier.ToString()),
                    instrumentType = "future",
                    presentValue = (string?)null,
                    fixedPrice = (string?)null,
                    direction = (string?)null,
                    bindingId = p.Position.Id,
                    instrumentId = p.Position.RetainedInstrumentId,
                    pricingBindingId = side.Id,
                    canonicalInstrumentId = side.Instrument.Id,
                    priceTick = side.Quote.TradingTick.ToString(),
                    markTick = side.Quote.ClearingIncrement.ToString(),
                    quoteMultiplier = side.Quote.Multiplier.ToString(),
                    contractId = side.Contract.Key.Id,
                    curve = side.Market.Curve.Code,
                    commodity = Source(side.Contract.Key.Revision).Commodity(side.Market.Curve.Code),
                    deliveryFrom = Date(side.Contract.DeliveryFrom),
                    deliveryTo = Date(side.Contract.DeliveryTo),
                    lots = row.Text("lots"),
                    quantity = p.Position.Quantity.Amount.ToString(),
                    unit = Unit(p.Position.Quantity.Specification),
                    executedAt = row.Text("booked_at"),
                    economicEffectiveAt = row.Text("effective_at"),
                    executionPrice = p.Execution.ExecutionPrice.Value.ToString(),
                    mark = p.Holding?.Mark.Value.ToString(),
                    markMinusPrice = p.Holding is { } held ? held.Mark.Subtract(held.ExecutionPrice).Value.ToString() : null,
                    executionPnl = p.Holding?.ExecutionPnl.Amount.ToString(),
                    currency = Currency(p.Position.Instrument.Currency),
                    settlement = "unprocessed",
                    unavailableReason = p.Reason,
                    commissions = CommissionLines.Wire(scope.Commissions[p.Trade.Id])
                };
            }).ToArray(),
            totals = positions.GroupBy(p => (p.Trade.BookId, p.Position.Instrument.Currency)).Select(g => new
            {
                bookId = g.Key.BookId,
                book = Name(g.Key.BookId),
                currencyReference = g.Key.Currency,
                currency = Currency(g.Key.Currency),
                executionPnl = g.Where(p => p.Holding is not null).Select(p => p.Holding!.ExecutionPnl).Aggregate((Money?)null, (sum, value) => sum?.Add(value) ?? value)?.Amount.ToString(),
                unvaluedPositions = g.Where(p => p.Reason is not null).Select(p => p.Trade.Id).Distinct().Count()
            }).ToArray()
        };
    }
    internal sealed record ResolvedTrades(ImmutableArray<JsonElement> Rows, Dictionary<Guid, FuturesMarketBinding> MarketBindings, ImmutableArray<Trade> Trades)
    {
        internal ImmutableDictionary<Guid, PreviewData> Sources { get; init; } = ImmutableDictionary<Guid, PreviewData>.Empty;
    }
    internal async Task<ResolvedTrades> ReadTrades(NpgsqlConnection connection, PreviewData data, ImmutableArray<JsonElement> books,
        ImmutableArray<Guid> bookIds, ImmutableArray<Guid> portfolioIds, CancellationToken ct, TradePositionSelection? selected = null, ImmutableHashSet<Guid>? trades = null)
    {
        var scope = BookScope.Select(books, bookIds, portfolioIds).Select(book => book.Id("id")).ToHashSet();
        var rows = await RevisionRows(connection, selected?.TradeId, false, ct, trades);
        rows = rows.Where(row => scope.Contains(row.Id("book_id"))).ToImmutableArray();
        selected?.Require(rows);
        var sources = ImmutableDictionary.CreateBuilder<Guid, PreviewData>();
        foreach (var source in rows.Select(r => new CatalogueSource(r.Id("definition_revision_id"), r.Id("reference_catalog_id"), r.Id("reference_revision_id"))).Distinct())
            sources.Add(source.DefinitionRevisionId, await MarketInputSelection.Terms(database, connection, data, source, ct));
        var sides = new Dictionary<Guid, FuturesMarketBinding>();
        foreach (var row in rows)
        {
            Convention(row.Text("implementation"));
            var exact = sources[row.Id("definition_revision_id")];
            var sideId = row.Id("side_id");
            if (!sides.ContainsKey(sideId)) sides.Add(sideId, Binding(exact, row.Text("curve_code"), row.Id("contract_id"), sideId, row.Text("implementation")));
        }
        var resolvedTrades = rows.GroupBy(r => r.Id("trade_id")).Select(group => new Trade(group.Key, group.First().Id("book_id"), group.Select(row =>
        {
            var binding = sides[row.Id("side_id")];
            return MaterializeHolding(row, binding);
        }).ToImmutableArray(), TradeParties.Read(manifest.CatalogId, group.First()))).ToImmutableArray();
        return new(rows, sides, resolvedTrades) { Sources = sources.ToImmutable() };
    }
    internal static TradeInstrument MaterializeHolding(JsonElement row, FuturesMarketBinding binding)
    {
        Convention(row.Text("implementation"));
        if (row.Text("settlement_state") != "unprocessed") throw Error("futures_settlement", "This holding requires a separately supported settlement model.");
        return FuturesExecution.Bind(row.Id("binding_id"), binding, row.Number("lots"), new UnitPrice(row.Number("execution_price"), binding.Quote),
            row.Instant("effective_at"), FuturesSettlementState.Unprocessed, row.Id("instrument_id"));
    }
    public async Task<JsonElement> Book(NpgsqlConnection connection, PreviewData data, InputFrame frame, FuturesBookRequest body, CancellationToken ct)
    {
        MarketInputSelection.RequireTerms(data, body.DefinitionRevisionId);
        TradeAnnotations.RequireServerFacts(body.ExecutedAt, body.TraderId, body.TraderRevision, body.TradeDate);
        Convention(body.Convention);
        if (body.KnowledgeMode != "current" || body.OperationId == Guid.Empty) throw Error("futures_input", "Booking needs explicit current knowledge and a stable operation identity.");
        var side = Binding(data, Text(body.Curve), body.ContractId, body.ContractId, body.Convention!);
        var position = FuturesExecution.Bind(Guid.NewGuid(), side, ExactDecimal.Parse(Text(body.Lots)), new UnitPrice(ExactDecimal.Parse(Text(body.ExecutionPrice)), side.Quote),
            frame.At, FuturesSettlementState.Unprocessed);
        var execution = FuturesExecution.Require(position);
        if (execution.ExecutedAt > frame.At || frame.At >= side.Contract.Expiry || frame.At < side.EligibleFrom)
            throw Error("futures_execution", "Execution and selected market date must be in the retained trading interval, with execution no later than the market date.");
        TradeAnnotations.ValidateShape(body.TraderId, body.TraderRevision, body.Memo);
        var brokers = new ExecutionBrokerSubmission(body.ClearingBrokerId, body.ClearingBrokerRevision, body.ExecutingBrokerId, body.ExecutingBrokerRevision, body.PositionEffect);
        await using var command = brokers.Command(connection, "SELECT security.book_futures_with_parties($1,$2,$3,$4,$5,$6,$7,$8,$9::numeric,$10::numeric,$11,$12,$13,$14,$15::jsonb)::text",
            "SELECT security.book_futures_with_brokers($1,$2,$3,$4,$5,$6,$7,$8,$9::numeric,$10::numeric,$11,$12,$13,$14,$15::jsonb,$16::jsonb)::text",
            manifest.CatalogId, body.OperationId, body.BookId, data.DefinitionRevision.RevisionId, body.Curve!, body.ContractId, frame.At, DBNull.Value,
            execution.Lots(position.Quantity).ToString(), execution.ExecutionPrice.Value.ToString(), body.Convention!, DBNull.Value, DBNull.Value, body.Memo is { } memo ? memo : DBNull.Value, TradeParties.Submitted(body.LegalEntityId, body.LegalEntityRevision, body.CounterpartyId, body.CounterpartyRevision));
        var outcome = JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
        // The booking determines its commissions in the same transaction; a retry returns what the first one recorded.
        if (!brokers.IsAbsent) await CommissionDeterminations.Determine(connection, manifest.CatalogId, body.OperationId, outcome.Id("tradeId"), CommissionDeterminations.Booking, ct);
        return outcome;
    }
    public async Task<JsonElement> Status(NpgsqlConnection connection, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw Error("futures_input", "Supply an exact operation identity.");
        await using var command = ScheduleStore.Command(connection, "SELECT security.futures_operation_status($1,$2)::text", manifest.CatalogId, operation);
        var result = await command.ExecuteScalarAsync(ct);
        return JsonSerializer.Deserialize<JsonElement>(result is string text ? text : "{\"found\":false,\"controlState\":\"current\"}");
    }
}
