using OpenEtrm.Shared.Calculation;
using System.Collections.Immutable;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;
using System.Globalization;
using System.Text.Json;

namespace OpenEtrm.Api;

// An operation selects every policy explicitly. Generated closes use the same
// authorized, retained trade projection as an interactive book calculation.
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record PortfolioValuationPolicy(string CurveNumericalPolicy,string RiskNumericalPolicy,
    string FuturesConvention,string SwapConvention,string RateNumericalPolicy,string DiscountInterpolationPolicy,
    string BumpConvention,string BumpBasis,[property:System.Text.Json.Serialization.JsonRequired]int? BumpTicks,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]string? PpaPendingActuals=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]FuturesOptionValuationPolicy? FuturesOptions=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]FuturesMarginValuationPolicy? NativeFutures=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]GasOwnedValuationPolicy? GasOwned=null);
public sealed record PortfolioPositionEvidence(Guid TradeId,int Revision,Guid BindingId,Guid InstrumentId,
    Guid ValuationId,Guid BookId,string Measure,Guid DefinitionRevisionId,int PublicationOrder,Quantity Quantity)
{
    public AccountingOwnerKey Owner{get;init;}=new(AccountingOwnerKind.Trade,TradeId);
    public PortfolioMarginCashOrigin? MarginCashOrigin{get;init;}
    public DeliveryCoverage? Coverage{get;init;}
    public string TradeReference{get;init;}="";
    public string InstrumentReference{get;init;}="";
    public string InstrumentType{get;init;}="";
}
// A risk exclusion records a position-specific price failure.
// The risk report lists the exact held binding; ordinary valuation remains independent.
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record ExcludedPosition(Guid TradeId,Guid BindingId,Guid BookId,string TradeReference,string InstrumentType,string Reason)
{
    // The held rows a run keeps. Every listed position must be exactly one of the held rows, in the book it names.
    internal static ImmutableArray<JsonElement> Keep(ImmutableArray<JsonElement> held,ImmutableArray<ExcludedPosition> excluded)
    {
        var kept=held.RemoveAll(row=>excluded.Any(e=>e.TradeId==row.Id("trade_id")&&e.BindingId==row.Id("binding_id")&&e.BookId==row.Id("book_id")&&
            e.TradeReference==TradingReference.Trade(row)));
        return held.Length-kept.Length==excluded.Length?kept:
            throw new MarketDataException("risk_contract","Every position a risk run leaves out must be a distinct held position in its scope.");
    }
}
public sealed record PortfolioFactor(PortfolioRiskAxis Axis,ExactDecimal BumpSize);
public sealed record PortfolioVolSurfaceTarget(Guid DefinitionRevisionId,VolSurfaceProductRef Product,Guid SurfaceRevisionId,
    Guid BindingId,int BindingRevision,Guid DefinitionId,int DefinitionVersion,string Model,string SolverPolicy)
{
    public string Id=>$"{DefinitionRevisionId:D}:{Product.ReferenceCatalogId:D}:{Product.ReferenceRevisionId:D}:{Product.Code}";
    public VolSurfaceShockTargetRequest Request=>new(DefinitionRevisionId,Product);
    public static PortfolioVolSurfaceTarget FromPin(RetainedVolSurfaceBinding pin)=>
        new(pin.DefinitionRevisionId,pin.Product,pin.SurfaceRevisionId,pin.BindingId,pin.BindingRevision,
            pin.DefinitionId,pin.DefinitionVersion,pin.Model,pin.SolverPolicy);
}
public sealed record PortfolioVolSurfaceBump(PortfolioVolSurfaceTarget Target,string Basis,ExactDecimal Size,string Convention)
{
    public string Id=>$"{Target.Id}:{Basis}";
    public string Measure=>Basis==VolSurfaceShockDefault.Relative?"relativeVega":"vega";
    public ConnectedVolatilityBump ToConnected()=>new(Target.SurfaceRevisionId,Basis,Size,Convention);
}
public sealed record PortfolioVolSurfaceShift(PortfolioVolSurfaceTarget Target,ExactDecimal Size,string Convention)
{
    public VolatilityShift ToShift()=>new(Target.SurfaceRevisionId,Size,Convention){ParallelSurface=true};
}
public sealed record PortfolioVolatilityFactorRisk(string Measure,Guid BookId,ReferenceKey Currency,string Factor,
    ExactMoney Up,ExactMoney Down,ExactMoney UpPnl,ExactMoney DownPnl,ExactVolatilitySensitivity Sensitivity);
public sealed record PortfolioVolatilityHoldingRisk(string Measure,string Factor,ExactVolatilityRiskPositionResult Position);
public sealed record PortfolioTotal(string Measure,Guid BookId,ExactMoney Value)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;
}
public sealed record PortfolioFactorRisk(string Measure,Guid BookId,ReferenceKey Currency,string Factor,
    ExactMoney Up,ExactMoney Down,ExactMoney UpPnl,ExactMoney DownPnl,ExactRiskDerivative Delta,ExactRiskDerivative Gamma);
public sealed record PortfolioDiscountEvidence(Guid InstrumentId,SidePaymentKey Payment,PaymentDiscount Input)
{public bool Ppa{get;init;} public Guid? SettlementDeterminationId{get;init;}}
public sealed record PortfolioInstantDiscountEvidence(Guid InstrumentId,SidePaymentFactor Input);
public sealed record PortfolioMarginCashOrigin(Guid FutureBindingId,Guid DeterminationId,DateTimeOffset OccurrenceAt,int MarginRevision);
public sealed record PortfolioConnectedScenario(DefinitionRevision Definitions,string ManifestId,string Id,string? ParentId,int Depth,GraphWork Work,ConnectedPreparationWork Preparation);
public sealed record PortfolioHoldingValue(string Measure,ExactRiskPositionValue Position);
public sealed record PortfolioHoldingRisk(string Measure,string Factor,ExactRiskPositionResult Position);
// The authorized original product materialization. Projection retains execution
// facts from the source loader; a PV position/basis cannot reconstruct them.
internal sealed record PortfolioProductSource(PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot,ValuationPortfolio Portfolio,string Measure)
{
    internal ImmutableArray<Trade> Trades{get;init;}=[];
    internal ImmutableArray<SwapStore.ResolvedSwapHolding> Swaps{get;init;}=[];
    internal ImmutableArray<FuturesOptionPosition> Options{get;init;}=[];
    internal ImmutableArray<PortfolioInputMarket> Inputs{get;init;}=[];
}
internal sealed record PortfolioOpeningScope(PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot,ImmutableArray<Guid> Books,bool WholeBooks)
{internal ImmutableArray<Guid>? SelectedTrades{get;init;}}
public sealed record PortfolioValuationResult(Guid SnapshotId,ScheduleContext Context,PortfolioValuationPolicy Policy,
    ImmutableArray<UnitPricingContract> ModelContracts,ImmutableArray<PortfolioPositionEvidence> Positions,
    ImmutableArray<PortfolioFactor> Factors,ImmutableArray<PortfolioTotal> Totals,
    ImmutableArray<PortfolioFactorRisk> Risk,RiskWork Work)
{
    public int UnassessedDays => Totals.Sum(total=>total.UnassessedDays);
    public bool Incomplete => UnassessedDays != 0;

    public ImmutableArray<PortfolioDiscountEvidence> DiscountInputs{get;init;}=[];
    public ImmutableArray<PortfolioInstantDiscountEvidence> InstantDiscountInputs{get;init;}=[];
    public ImmutableArray<ValuationReceipt> PpaReceipts{get;init;}=[];
    public ImmutableArray<BookValueMeasures> PpaMeasures{get;init;}=[];
    public ImmutableArray<PortfolioConnectedScenario> ConnectedScenarios{get;init;}=[];
    public ImmutableArray<PortfolioHoldingValue> BasePositions{get;init;}=[];
    public ImmutableArray<PortfolioHoldingRisk> HoldingRisk{get;init;}=[];
    public ImmutableArray<PortfolioVolSurfaceBump> VolatilityFactors{get;init;}=[];
    public ImmutableArray<PortfolioVolatilityFactorRisk> VolatilityRisk{get;init;}=[];
    public ImmutableArray<PortfolioVolatilityHoldingRisk> VolatilityHoldingRisk{get;init;}=[];
    public RiskDetail Detail{get;init;}=RiskDetail.Books;
}

public sealed class PortfolioValuation(PreviewDatabase database)
{
    public const string PpaMeasure="ppa_value_excluding_overdue";
    public const string FuturesMeasure="futures_execution_pnl";
    public const string SwapMeasure="swap_present_value";
    private const string FutureType="future",SwapType="financial_swap",HeatRateType="heat_rate";
    public sealed record MarketPartition(PreviewData Data,InputFrame Frame,MarketSnapshot Snapshot,
        PreparedConnectedPortfolioRisk Connected,ImmutableArray<string> Measures,
        ConnectedMarketEvidence Evidence,ConnectedPreparationWork Preparation)
    {
        internal CustomCurves.PreparedMarket? InputMarket{get;init;}
        internal ImmutableArray<QuoteFactor>? EconomicFactors{get;init;}
        public ImmutableArray<QuoteFactor> Factors=>EconomicFactors??Connected.Factors;
        public string ScenarioId=>Connected.Scenario.Id;
    }
    public sealed record Prepared(Guid SnapshotId,ScheduleContext Context,PortfolioValuationPolicy Policy,
        ImmutableArray<MarketPartition> Markets,ImmutableArray<PortfolioPositionEvidence> Positions,
        ImmutableArray<PortfolioDiscountEvidence> DiscountInputs,ImmutableArray<ExcludedPosition> Excluded)
    {
        public ImmutableArray<PortfolioInstantDiscountEvidence> InstantDiscountInputs{get;init;}=[];
        internal ImmutableDictionary<MeasureBinding,FuturesMarginRead> FuturesMargin{get;init;}=ImmutableDictionary<MeasureBinding,FuturesMarginRead>.Empty;
        internal ImmutableArray<PortfolioProductSource> Sources{get;init;}=[];
        internal ImmutableArray<PortfolioInputMarket> InputMarkets{get;init;}=[];
        internal GasOwnedPortfolioRead? OwnedGas{get;init;}
        internal PortfolioOpeningScope? OpeningScope{get;init;}
        internal ImmutableArray<PpaPortfolioInput> Ppas{get;init;}=[];
        internal long PpaRows=>Ppas.Sum(p=>p.Rows);
        // The option inputs this preparation calibrated, the work it took, and the calibration mode of each valued option binding.
        internal FuturesOptionMarkets? Options{get;init;}
        public FuturesOptionWork? OptionWork{get;init;}
        public ImmutableDictionary<(Guid TradeId,Guid BindingId),string> OptionModes{get;init;}=ImmutableDictionary<(Guid,Guid),string>.Empty;
        public ImmutableArray<FuturesOptionCalibrationReceipt> OptionCalibrations=>Options?.Receipts??[];
        public ImmutableArray<RetainedVolSurfaceBinding> VolSurfaceBindings=>Options?.VolSurfaceBindings??[];
        internal ImmutableArray<(PreviewData Data,InputFrame Frame)> OptionSourceMarkets{get;init;}=[];
        public ScenarioWork MaterializationWork{get;init;}=new(0,0,0,0);
        public int MaterializationScenarioCount{get;init;}
        public ImmutableArray<QuoteFactor> Factors=>QuoteFactors.Union(Markets.SelectMany(m=>m.Factors));
        public ImmutableArray<ConnectedMarketEvidence> ConnectedMarkets=>Markets.Select(m=>m.Evidence).ToImmutableArray();
    }
    // The largest price step the held valuations declare for each quoted price, in whichever market partition they are
    // priced: a price has one step in every partition.
    internal static Dictionary<InputKey,ExactDecimal> LargestPriceSteps(IEnumerable<KeyValuePair<InputKey,ExactDecimal>> declared)
    {
        var steps=new Dictionary<InputKey,ExactDecimal>();
        foreach(var (input,step) in declared)if(!steps.TryGetValue(input,out var largest)||largest.CompareTo(step)<0)steps[input]=step;
        return steps;
    }
    // D506: a factor's symmetric bump is a number of its quote's trading ticks, or, for existing-close risk only, the default
    // shock its curves give it at the close (D502), which states no tick count. A consumer whose bumps a request states, or a
    // generated pilot close, which has no pinned sizes across its phases, admits trading ticks only.
    public const string TradingTickBasis="trading_tick",CurveDefaultBasis="curve_default";
    public static void ValidatePolicy(PortfolioValuationPolicy policy,bool curveDefaults=false)
    {
        if(policy is null||policy.CurveNumericalPolicy!=CurveModel.NumericalPolicy||policy.RiskNumericalPolicy!=RiskEngine.ExactNumericalPolicy||
            (!FuturesMarginValuationPolicy.IsNative(policy.FuturesConvention)&&policy.FuturesConvention!=FuturesRisk.Implementation)||policy.SwapConvention!=SwapStore.Convention||
            policy.RateNumericalPolicy!=ZeroRateCurve.Policy||policy.DiscountInterpolationPolicy!=DiscountInterpolation.Policy||
            policy.BumpConvention!=QuoteBump.Convention||
            !(policy.BumpBasis==TradingTickBasis&&policy.BumpTicks is >=1 and <=100||curveDefaults&&policy.BumpBasis==CurveDefaultBasis&&policy.BumpTicks is null))
            throw new MarketDataException("portfolio_policy",curveDefaults?"Select the supported exact valuation policies and symmetric bumps of one to 100 trading ticks, or each curve's default shock, explicitly.":
                "Select the supported exact valuation policies and one to 100 symmetric trading ticks explicitly.");
        policy.FuturesOptions?.Validate();
        policy.GasOwned?.Validate();
        if(FuturesMarginValuationPolicy.IsNative(policy.FuturesConvention))
            (policy.NativeFutures??throw new MarketDataException("portfolio_policy","Native futures valuation requires explicit cash-discount and timing policies.")).Validate(policy.FuturesConvention);
        else if(policy.NativeFutures is not null)throw new MarketDataException("portfolio_policy","The selected futures valuation convention conflicts with native margin inputs.");
    }
    public async Task<PortfolioValuationResult> Calculate(NpgsqlConnection connection,PreviewData data,InputFrame frame,
        ScheduleContext context,ImmutableArray<Guid> bookIds,PortfolioValuationPolicy policy,CancellationToken ct,bool requireNativeEvidence=false)
    {
        ValidatePolicy(policy);
        if(policy.FuturesOptions?.Physical is not null)await FuturesOptionPhysicalPermissionAdmission.Capture(connection,database,ct);
        var exact=PinnedContext.Exact(context);
        await RequireValuationContext(connection,exact,frame.At,ct);
        var snapshot=data.Snapshot(frame);
        var prepared=await Prepare(connection,data,frame,snapshot,exact,bookIds,policy,[],excluded:[],ct);
        if(requireNativeEvidence)CloseBookRiskJobs.RequireNativeEvidence(prepared);
        var bumps=await CurveShockSizing.CloseBumps(database,connection,prepared,frame.At,policy,ct);
        var result=Calculate(prepared,bumps,[],RiskDetail.Books,ct);
        await RequireValuationContext(connection,exact,snapshot.ValuationAt,ct);
        return result;
    }
    private async Task RequireValuationContext(NpgsqlConnection connection,ScheduleContext context,DateTimeOffset at,CancellationToken ct)
    {
        await using var guard=ScheduleStore.Command(connection,"SELECT security.require_bound_market_context($1,$2,$3)",database.Manifest.CatalogId,context.ContextId!.Value,at);
        await guard.ExecuteNonQueryAsync(ct);
    }
    private sealed class PreparationScope(DefinitionRevision definitions,InputFrame frame,MarketSnapshot snapshot,
        ScheduleContext context,ImmutableArray<Guid> books,RiskTradeSelection? selection)
    {
        internal ImmutableArray<SwapStore.ResolvedSwapHolding>? Swaps;
        internal readonly Dictionary<DefinitionRevision,(MarketSnapshot Snapshot,ImmutableArray<FuturesOptionPosition> Positions,FuturesOptionMarket Market)> Options=[];
        internal ContractObservationSamples.History Histories{get;}=new();
        internal void Require(PreviewData data,InputFrame selected,MarketSnapshot inputs,ScheduleContext exact,ImmutableArray<Guid> selectedBooks,RiskTradeSelection? selectedTrades)
        {
            if(data.DefinitionRevision!=definitions||selected!=frame||!snapshot.HasSameInputs(inputs)||exact!=context||!books.SequenceEqual(selectedBooks)||!ReferenceEquals(selection,selectedTrades))
                throw new MarketDataException("portfolio_context","Resolved holdings belong to one exact operation, market frame, certified context and book scope.");
        }
    }

    // D220: a portfolio risk run values every held position the selected close can value. One preparation
    // normally values them all. Position-specific price failures
    // are listed and left out, with the reasons the Blotter reports, and the rest prepared;
    // a failure that remains fails the run.
    public async Task<Prepared> PrepareValued(NpgsqlConnection connection,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        ScheduleContext context,ImmutableArray<Guid> bookIds,PortfolioValuationPolicy policy,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental,CancellationToken ct,RiskTradeSelection? selection=null,string? volatilityDynamics=null)
    {
        var operation=new PreparationScope(data.DefinitionRevision,frame,snapshot,context,bookIds,selection);
        if(FuturesMarginValuationPolicy.IsNative(policy.FuturesConvention))
            return await PrepareCore(connection,data,frame,snapshot,context,bookIds,policy,supplemental,[],ct,operation:operation,selection:selection,volatilityDynamics:volatilityDynamics);
        try{return await PrepareCore(connection,data,frame,snapshot,context,bookIds,policy,supplemental,[],ct,operation:operation,selection:selection,volatilityDynamics:volatilityDynamics);}
        catch(MarketDataException error) when(FuturesOptionMarket.Excludable(error.Code)){}
        var excluded=await Unvalued(connection,data,frame,snapshot,context,bookIds,policy,supplemental,operation,ct,selection,volatilityDynamics);
        return await PrepareCore(connection,data,frame,snapshot,context,bookIds,policy,supplemental,excluded,ct,operation:operation,selection:selection,volatilityDynamics:volatilityDynamics);
    }
    // The held futures, swaps, gas and options the Blotter reports unvalued at the selected close, by trade reference, each in its book.
    private async Task<ImmutableArray<ExcludedPosition>> Unvalued(NpgsqlConnection connection,PreviewData data,InputFrame frame,
        MarketSnapshot snapshot,ScheduleContext context,ImmutableArray<Guid> bookIds,PortfolioValuationPolicy policy,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental,PreparationScope operation,CancellationToken ct,RiskTradeSelection? selection,string? volatilityDynamics=null)
    {
        var exact=PinnedContext.Exact(context);
        snapshot=MarketSnapshotBinding.Bind(snapshot,exact.ContextId!.Value,SchedulePreview.ParseAt(exact.KnownAt));
        var futuresStore=new FuturesStore(database);
        var futures=await futuresStore.ReadTrades(connection,data,await futuresStore.Books(connection,ct),bookIds,[],ct,trades:selection?.Ids);
        var markets=ImmutableDictionary.CreateBuilder<CurveRequest,string>();
        foreach(var source in (await futuresStore.Inputs(connection,frame,futures,MarketInputSelection.WithRoot(data,frame,supplemental),false,ct)).Values)
        {
            var selected=MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame),exact.ContextId!.Value,SchedulePreview.ParseAt(exact.KnownAt));
            var held=FuturesStore.InSource(futures.Trades,source.Data.DefinitionRevision);
            foreach(var failure in ValuationStatus.BuildValued(requests=>source.Data.Model.Build(selected,requests),
                [..held.SelectMany(t=>t.Instruments.Select(p=>FuturesExecution.Require(p).MarketBinding.Market)).Distinct()]).Unvalued)
                markets.Add(failure.Key,failure.Value);
        }
        var rows=futures.Rows.ToDictionary(r=>(r.Id("trade_id"),r.Id("binding_id")));
        var unvalued=ImmutableArray.CreateBuilder<(JsonElement Row,string Reason)>();
        if(operation.Swaps is not {} swaps)
        {
            // A discount input can fail while holdings are being resolved,
            // before the connected portfolio exists. Keep the scalar admission
            // path for that case, including its established reason precedence.
            var scalar=await new SwapStore(database).Holdings(connection,data,frame,bookIds,[],ct,trades:selection?.Ids);
            unvalued.AddRange(scalar.Unvalued);
        }
        else foreach(var group in swaps.GroupBy(holding=>holding.Snapshot.Definitions).OrderBy(group=>group.Key.RevisionId))
        {
            async Task Value(ImmutableArray<SwapStore.ResolvedSwapHolding> block)
            {
                var source=block[0];var portfolio=SwapPortfolio(block);
                var dependencies=portfolio.Declare(source.Snapshot).SelectMany(contract=>contract.Dependencies).Distinct().ToImmutableArray();
                var connected=await CustomCurves.PrepareMarket(connection,database,source.Data,source.Frame,source.Snapshot,exact,
                    portfolio.Instruments,dependencies,CustomCurves.MarketPreparation.ValuationDependencies,ct,activePrices:SwapPrices(block),sourceHistories:operation.Histories);
                var prepared=RiskEngine.PrepareConnected(connected.Valuation,connected.Bindings,[portfolio],connected.Authority,ct);
                _=RiskEngine.CalculateExact(prepared,[],RiskEngine.ExactNumericalPolicy,ct,RiskDetail.Books);
            }
            unvalued.AddRange((await ValuationStatus.Qualify(group.ToImmutableArray(),Value,ct))
                .Select(item=>(item.Position.Row,item.Reason)));
        }
        // A gas position whose own market data is missing (D360's expired delivery mark among them) is left out; any other refusal fails the run.
        async Task ValueGas(ImmutableArray<GasPosition> block)
        {
            foreach(var market in await GasPortfolio.Prepare(connection,database,frame,block,MarketInputSelection.WithRoot(data,frame,supplemental),false,ct))
            {
                var dependencies=market.Portfolio.Declare(market.Snapshot).SelectMany(contract=>contract.Dependencies).Distinct().ToImmutableArray();
                var connected=await CustomCurves.PrepareMarket(connection,database,market.Data,market.Frame,market.Snapshot,exact,market.Portfolio.Instruments,dependencies,
                    CustomCurves.MarketPreparation.ValuationDependencies,ct,activePrices:market.ActivePrices);
                _=RiskEngine.CalculateExact(RiskEngine.PrepareConnected(connected.Valuation,connected.Bindings,[market.Portfolio],connected.Authority,ct),[],RiskEngine.ExactNumericalPolicy,ct,RiskDetail.Books);
            }
        }
        var gas=await ValuationStatus.Qualify(await GasPositions.ReadComplete(connection,database.Manifest,bookIds,[],ct,selection?.Ids),ValueGas,ct);
        var options=await FuturesOptionPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids);
        var optionExclusions=ImmutableArray.CreateBuilder<ExcludedPosition>();
        var businessDate=PublishedSchedules.ContextDate(exact);
        foreach(var source in await FuturesOptionPortfolio.Inputs(connection,database,frame,options,MarketInputSelection.WithRoot(data,frame,supplemental),false,ct))
        {
            var selected=MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame),exact.ContextId!.Value,SchedulePreview.ParseAt(exact.KnownAt));
            optionExclusions.AddRange((await OptionMarket(connection,source.Data,source.Frame,selected,businessDate,source.Positions,policy,operation,null,volatilityDynamics,ct)).Unvalued(source.Positions));
        }
        ExcludedPosition Listed(JsonElement row,string instrumentType,string reason)=>
            new(row.Id("trade_id"),row.Id("binding_id"),row.Id("book_id"),TradingReference.Trade(row),instrumentType,reason);
        return [..futures.Trades.SelectMany(t=>t.Instruments.Select(p=>(Trade:t,Position:p,Market:FuturesExecution.Require(p).MarketBinding.Market)))
                .Where(p=>markets.ContainsKey(p.Market)).Select(p=>Listed(rows[(p.Trade.Id,p.Position.Id)],FutureType,markets[p.Market]))
            .Concat(unvalued.Select(u=>Listed(u.Row,u.Row.Text("implementation")==CrossCommodityScheduledSwap.Implementation?HeatRateType:SwapType,u.Reason)))
            .Concat(gas.Select(u=>Listed(u.Position.Head,GasPositions.Type,u.Reason)))
            .Concat(optionExclusions).OrderBy(e=>e.TradeReference,StringComparer.Ordinal).ThenBy(e=>e.BindingId)];
    }
    // Prepares every held position in scope except exactly the excluded ones. Any failure fails it.
    public async Task<Prepared> Prepare(NpgsqlConnection connection,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        ScheduleContext context,ImmutableArray<Guid> bookIds,PortfolioValuationPolicy policy,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental,ImmutableArray<ExcludedPosition> excluded,CancellationToken ct,
        ImmutableArray<ConnectedMarketEvidence>? retainedGraphs=null,CloseBookRiskDefinition? closePolicy=null,RiskTradeSelection? selection=null,bool accounting=false,
        ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerVolSurfaces=null,string? volatilityDynamics=null)
        =>await PrepareCore(connection,data,frame,snapshot,context,bookIds,policy,supplemental,excluded,ct,retainedGraphs,closePolicy,selection:selection,accounting:accounting,workerVolSurfaces:workerVolSurfaces,volatilityDynamics:volatilityDynamics);

    private async Task<Prepared> PrepareCore(NpgsqlConnection connection,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        ScheduleContext context,ImmutableArray<Guid> bookIds,PortfolioValuationPolicy policy,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental,ImmutableArray<ExcludedPosition> excluded,CancellationToken ct,
        ImmutableArray<ConnectedMarketEvidence>? retainedGraphs=null,CloseBookRiskDefinition? closePolicy=null,PreparationScope? operation=null,RiskTradeSelection? selection=null,bool accounting=false,
        ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerVolSurfaces=null,string? volatilityDynamics=null)
    {
        // Only an existing-close operation sizes its bumps by curve defaults (D506).
        ValidatePolicy(policy,curveDefaults:closePolicy is not null);ct.ThrowIfCancellationRequested();
        VolSurfaceDynamics.ValidateOptional(volatilityDynamics);
        if(volatilityDynamics is not null&&policy.FuturesOptions?.ScenarioPolicy!=FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            throw new MarketDataException("vol_dynamics_policy",VolSurfaceBindingStore.Refusal("vol_dynamics_policy"));
        if(policy.FuturesOptions?.Physical is not null)await FuturesOptionPhysicalPermissionAdmission.Capture(connection,database,ct);
        operation?.Require(data,frame,snapshot,context,bookIds,selection);
        if(excluded.IsDefault||excluded.Any(e=>e is null||(e.InstrumentType==FuturesOptionPositions.Type?!FuturesOptionMarket.Excludable(e.Reason):
            !ValuationStatus.PositionSpecific(e.Reason))))
            throw new MarketDataException("risk_contract","A risk run leaves out only held positions, each with a position-specific valuation reason.");
        var exact=await new KnowledgeResolver(database.Manifest.CatalogId).Retained(connection,PinnedContext.Exact(context),ct);
        context=exact;
        if(bookIds.IsDefaultOrEmpty||bookIds.Length>128||bookIds.Distinct().Count()!=bookIds.Length||bookIds.Any(id=>id==Guid.Empty)||
            snapshot.Definitions!=data.DefinitionRevision||frame.ContextId!=exact.ContextId||frame.Id!=snapshot.Id||frame.At!=snapshot.ValuationAt||
            frame.Time.Date!=PublishedSchedules.ContextDate(exact))
            throw new MarketDataException("portfolio_context","Select explicit books and exact market frames under one certified effective context.");
        if(closePolicy is not null)
        {
            if(!(await LngPositions.Read(connection,database.Manifest,bookIds,[],ct)).IsEmpty)
                throw new MarketDataException("lng_close_scope","Generated close valuation for LNG is not qualified.");
            await PhysicalCrudeStore.RequireCloseScope(connection,database.Manifest.CatalogId,bookIds,[],ct);
            await PhysicalGasStore.RequirePortfolioScope(connection,database.Manifest.CatalogId,bookIds,[],ct);
        }
        var known=SchedulePreview.ParseAt(exact.KnownAt);
        snapshot=MarketSnapshotBinding.Bind(snapshot,exact.ContextId!.Value,known);
        if(!MarketSnapshotBinding.Bind(data.Snapshot(frame),exact.ContextId.Value,known).HasSameInputs(snapshot))
            throw new MarketDataException("portfolio_context","Every selected observation and use must match the exact authorized snapshot inputs.");
        if(closePolicy is not null&&(selection is not null||!excluded.IsEmpty||!supplemental.IsEmpty||closePolicy.ValuationPolicy!=policy||!closePolicy.BookIds.SequenceEqual(bookIds)))
            throw new MarketDataException("pilot_close_inputs","A close calculation requires its complete exact scope without excluded positions or supplemental markets.");
        var ppas=ImmutableArray.CreateBuilder<(PpaPortfolioInput Prepared,PreviewData Data,InputFrame Frame)>();
        var ppaScope=await PpaPortfolio.Scope(connection,database.Manifest.CatalogId,frame,context,bookIds,ct,selection?.For("ppa"));
        foreach(var source in await PpaPortfolio.Inputs(connection,database,frame,ppaScope,MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null||closePolicy is not null,ct))
        {
            var preparedPpa=await PpaPortfolio.Prepare(connection,source.Data,source.Frame,context,source.Scope,
                closePolicy?.PendingActuals??policy.PpaPendingActuals,closePolicy is null?SchedulePreview.ParseAt(exact.KnownAt):frame.At,
                closePolicy is null?IntervalKnowledgePolicy.ResolvedCutoff:IntervalKnowledgePolicy.ValuationInstant,ct);
            if(preparedPpa is not null)ppas.Add((preparedPpa,source.Data,source.Frame));
        }
        var futuresStore=new FuturesStore(database);
        var books=await futuresStore.Books(connection,ct);
        var futures=await futuresStore.ReadTrades(connection,data,books,bookIds,[],ct,trades:selection?.Ids);
        var swapExclusions=excluded.Where(e=>e.InstrumentType is SwapType or HeatRateType).ToImmutableArray();
        var futureExclusions=excluded.Where(e=>e.InstrumentType==FutureType).ToImmutableArray();
        if(FuturesMarginValuationPolicy.IsNative(policy.FuturesConvention)&&!futureExclusions.IsEmpty)
            throw new MarketDataException("risk_contract","Native futures valuation requires complete accepted holdings and cash without exclusions.");
        var optionExclusions=excluded.Where(e=>e.InstrumentType==FuturesOptionPositions.Type).ToImmutableArray();
        var gasExclusions=excluded.Where(e=>e.InstrumentType==GasPositions.Type).Select(e=>(e.TradeId,e.BindingId)).ToHashSet();
        var swaps=operation?.Swaps is {} resolved
            ?await ReuseSwapHoldings(connection,resolved,bookIds,swapExclusions,exact,frame.At,ct)
            :await new SwapStore(database).ReadRiskHoldings(connection,data,frame,bookIds,swapExclusions,ct,snapshot,supplemental,selection?.Ids);
        // Reuse only within this exact operation. Current book and retained
        // source authority are rechecked before cached holdings can return.
        if(operation is not null&&excluded.IsEmpty)operation.Swaps=swaps;
        var kept=ExcludedPosition.Keep(futures.Rows,futureExclusions).Select(r=>(r.Id("trade_id"),r.Id("binding_id"))).ToHashSet();
        var futuresTrades=futures.Trades.Where(t=>t.Instruments.Any(p=>kept.Contains((t.Id,p.Id)))).Select(t=>t.Instruments.All(p=>kept.Contains((t.Id,p.Id)))?t:
            new Trade(t.Id,t.BookId,[..t.Instruments.Where(p=>kept.Contains((t.Id,p.Id)))],t.Booking)).ToImmutableArray();
        var materialized=new List<PortfolioProductSource>();
        var materializationWork=new ScenarioWork(0,0,0,0);var materializationScenarios=0;
        var evidence=ImmutableArray.CreateBuilder<PortfolioPositionEvidence>();
        var instantDiscounts=ImmutableArray.CreateBuilder<PortfolioInstantDiscountEvidence>();
        var margins=ImmutableDictionary.CreateBuilder<MeasureBinding,FuturesMarginRead>();
        GasOwnedPortfolioRead? ownedGas=null;
        if(selection is not null)
        {
            if(policy.GasOwned is not null)
                throw new MarketDataException("gas_owned_scope","Choose whole books for independently owned gas, or the explicit trade-only scope without a gas ownership policy.");
        }
        else if(await GasOwnedPortfolio.RequireScope(connection,database,frame,bookIds,policy.GasOwned is not null,ct))
        {
            ownedGas=await GasOwnedHoldings.Read(connection,database,frame,snapshot,bookIds,ct,
                MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,policy.GasOwned);
            foreach(var market in await GasOwnedPortfolio.Prepare(connection,database,ownedGas,policy.GasOwned!,ct))
            {
                materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,market.Measure));
                evidence.AddRange(market.Evidence);instantDiscounts.AddRange(market.DiscountInputs);
            }
        }
        if(await GasParkLoanPositions.Present(connection,database,frame,bookIds,selection?.Ids.ToImmutableArray(),ct))
        {
            if(closePolicy is not null)throw new MarketDataException("gas_park_loan_close","Generated close valuation for this agreement profile requires separate qualification.");
            var serviceScope=await GasParkLoanPortfolio.Scope(connection,database,frame,snapshot,bookIds,ct,selection?.Ids.ToImmutableArray());
            foreach(var service in await GasParkLoanPortfolio.Prepare(connection,database,serviceScope,frame,snapshot,
                MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct))
            {
                materialized.Add(new(service.Data,service.Frame,service.Snapshot,service.Portfolio,GasParkLoanTicket.Measure));
                evidence.AddRange(service.Evidence);instantDiscounts.AddRange(service.DiscountInputs);
            }
        }
        if(await GasParkCustodyPositions.Present(connection,database,frame,bookIds,selection?.Ids.ToImmutableArray(),ct))
        {
            if(closePolicy is not null)throw new MarketDataException("gas_custody_close","Generated close valuation for retained-title custody requires separate qualification.");
            var agreements=await GasParkCustodyPositions.Read(connection,database,frame,bookIds,[],ct,trades:selection?.Ids);
            foreach(var service in await GasParkCustodyPortfolio.PrepareAgreements(connection,database,frame,snapshot,
                [..agreements.Select(a=>a.Agreement)],MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,false,ct))
            {
                materialized.Add(new(service.Data,service.Frame,service.Snapshot,service.Portfolio,GasParkCustodyTicket.Measure));
                evidence.AddRange(service.Evidence);instantDiscounts.AddRange(service.DiscountInputs);
            }
        }
        if(await GasTransportFinancialPositions.Present(connection,database,frame,bookIds,selection?.Ids.ToImmutableArray(),ct))
        {
            if(closePolicy is not null)throw new MarketDataException("gas_transport_financial_close","Generated close valuation for this Transport profile requires separate qualification.");
            var agreements=await GasTransportFinancialPositions.Read(connection,database,frame,bookIds,[],ct,trades:selection?.Ids);
            foreach(var service in await GasTransportFinancialPortfolio.PrepareAgreements(connection,database,frame,snapshot,
                [..agreements.Select(a=>a.Agreement)],MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,false,ct))
            {
                materialized.Add(new(service.Data,service.Frame,service.Snapshot,service.Portfolio,GasTransportFinancialTicket.Measure));
                evidence.AddRange(service.Evidence);instantDiscounts.AddRange(service.DiscountInputs);
            }
        }
        var heldGas=await GasPositions.ReadComplete(connection,database.Manifest,bookIds,[],ct,selection?.Ids);
        if(!gasExclusions.IsSubsetOf(heldGas.Select(p=>(p.Trade,p.Binding))))
            throw new MarketDataException("risk_contract","Every excluded gas position must be a held position in scope.");
        var gas=await GasPortfolio.Prepare(connection,database,frame,[..heldGas.Where(p=>!gasExclusions.Contains((p.Trade,p.Binding)))],
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in gas)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,market.Measure));
            evidence.AddRange(market.Evidence);
        }
        var lng=await LngPortfolio.Prepare(connection,database,frame,
            await LngPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in lng)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,LngPositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        var operating=await OperatingPortfolio.Prepare(connection,database,frame,
            await OperatingPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in operating)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,OperatingPositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        var recs=await RecPortfolio.Prepare(connection,database,frame,
            await RecPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in recs)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,RecPositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        var heatRateCalls=await HeatRateCallPortfolio.Prepare(connection,database,frame,
            await HeatRateCallPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in heatRateCalls)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,HeatRateCallPositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        var gasStorage=await GasStoragePortfolio.Prepare(connection,database,frame,
            await GasStoragePositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in gasStorage)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,GasStoragePositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        var crude=await CrudePortfolio.Prepare(connection,database,frame,
            await CrudePositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids),
            MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
        foreach(var market in crude)
        {
            materialized.Add(new(market.Data,market.Frame,market.Snapshot,market.Portfolio,CrudePositions.Measure));
            evidence.AddRange(market.Evidence);
        }
        foreach(var source in (await futuresStore.Inputs(connection,frame,futures,MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct)).Values)
        {
            var held=FuturesStore.InSource(futuresTrades,source.Data.DefinitionRevision);
            if(held.IsEmpty)continue;
            var selected=MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame),exact.ContextId!.Value,known);
            if(FuturesMarginValuationPolicy.IsNative(policy.FuturesConvention))
            {
                var native=await FuturesMarginPortfolio.Read(connection,database,source.Data,source.Frame,selected,held,policy.NativeFutures!,exact,ct);
                if(policy.NativeFutures!.Economic is not null&&selection is not null&&native.Accepted.Values.Any(r=>
                    r.State.Status==FuturesMarginStatus.FinalMarginDetermined&&r.State.AcceptedDelivery is not null))
                    throw new MarketDataException("futures_economic_scope","Choose the complete owned book scope to retain physical obligations and inventory after final margin.");
                var measure=policy.NativeFutures!.Economic is null?FuturesMarginPortfolio.Measure:FuturesEconomicValuationPolicy.Version;
                materialized.Add(new(source.Data,source.Frame,selected,native.Portfolio,measure){Trades=held,Inputs=native.Inputs});
                instantDiscounts.AddRange(native.DiscountInputs);
                foreach(var pair in native.Accepted)margins.Add(pair.Key,pair.Value);
                var owners=native.Accepted.SelectMany(pair=>pair.Value.CashBindings.Select(b=>(Key:new MeasureBinding(pair.Key.TradeId,b.Id),Origin:pair.Key))
                    .Append((Key:pair.Key,Origin:pair.Key))).ToDictionary(p=>p.Key,p=>p.Origin);
                var nativeRows=futures.Rows.ToDictionary(r=>new MeasureBinding(r.Id("trade_id"),r.Id("binding_id")));
                foreach(var position in native.Portfolio.Positions)
                {
                    var row=nativeRows[owners[new(position.TradeId,position.BindingId)]];
                    if(row.Id("binding_id")==position.BindingId)
                        evidence.Add(Evidence(row,position,measure,"binding_publication",FutureType));
                    else
                    {
                        var margin=native.Accepted[new(position.TradeId,row.Id("binding_id"))];var origin=margin.CashOrigins.Single(o=>o.BindingId==position.BindingId);
                        evidence.Add(new(position.TradeId,margin.TradeRevision,position.BindingId,position.ValuationId,position.ValuationId,position.BookId,
                            measure,source.Data.DefinitionRevision.RevisionId,origin.PublicationOrder,position.Quantity)
                        {TradeReference=TradingReference.Trade(row),InstrumentReference=position.ValuationId.ToString(),InstrumentType="cash_payment",
                            MarginCashOrigin=new(row.Id("binding_id"),origin.DeterminationId,origin.OccurrenceAt,margin.MarginRevision)});
                    }
                }
                continue;
            }
            var (market,portfolio)=FuturesRisk.PreparePortfolio(held,selected,source.Data.Model,policy.FuturesConvention,ct);
            materializationWork=materializationWork with{RebuiltCurveNodes=materializationWork.RebuiltCurveNodes+market.EvaluatedConstituents,
                ReusedCurveNodes=materializationWork.ReusedCurveNodes+market.ReusedConstituents};materializationScenarios++;
            materialized.Add(new(source.Data,source.Frame,selected,portfolio,FuturesMeasure){Trades=held});
            var rows=futures.Rows.ToDictionary(r=>(r.Id("trade_id"),r.Id("binding_id")));
            foreach(var position in portfolio.Positions)
            {
                var row=rows[(position.TradeId,position.BindingId)];
                evidence.Add(Evidence(row,position,FuturesMeasure,"binding_publication",FutureType));
            }
        }
        foreach(var marketHoldings in swaps.GroupBy(h=>h.Snapshot.Definitions).OrderBy(g=>g.Key.RevisionId))
        {
            var holdings=marketHoldings.ToImmutableArray();var portfolio=SwapPortfolio(holdings);
            if(accounting)
            {
                var facts=ImmutableDictionary.CreateBuilder<MeasureBinding,BindingAccountingFacts>();
                foreach(var holding in holdings)
                {
                    var owner=new AccountingPositionKey(holding.Row.Id("trade_id"),holding.Row.Id("binding_id"),holding.Row.Id("book_id"));
                    facts.Add(new(owner.TradeId,owner.BindingId),new(owner,exact.ContextId!.Value,SchedulePreview.ParseAt(exact.KnownAt),[]));
                }
                portfolio=new(portfolio.Instruments,portfolio.Positions,portfolio.Setup with{AccountingFacts=facts.ToImmutable()});
            }
            var source=holdings[0];materialized.Add(new(source.Data,source.Frame,source.Snapshot,portfolio,SwapMeasure){Trades=SwapTrades(holdings),Swaps=holdings});
            var rows=marketHoldings.ToDictionary(h=>h.Row.Id("trade_id"),h=>h.Row);
            foreach(var position in portfolio.Positions)
                evidence.Add(Evidence(rows[position.TradeId],position,SwapMeasure,"publication_order",marketHoldings.Single(h=>h.Row.Id("trade_id")==position.TradeId).Instrument is CrossCommodityScheduledSwap?"heat_rate":SwapType));
        }
        foreach(var ppa in ppas)
        {
            var selected=MarketSnapshotBinding.Bind(ppa.Data.Snapshot(ppa.Frame),exact.ContextId!.Value,known);
            materialized.Add(new(ppa.Data,ppa.Frame,selected,ppa.Prepared.Portfolio,PpaMeasure));evidence.AddRange(ppa.Prepared.Evidence);
        }
        var optionPositions=await FuturesOptionPositions.Read(connection,database.Manifest,bookIds,[],ct,trades:selection?.Ids);
        var optionMarkets=ImmutableArray.CreateBuilder<FuturesOptionMarket>();
        var optionSourceMarkets=ImmutableArray.CreateBuilder<(PreviewData Data,InputFrame Frame)>();
        var optionWork=new FuturesOptionWork(0,0,0,0,0);
        var optionModes=ImmutableDictionary<(Guid,Guid),string>.Empty;
        var allOptionExclusions=ImmutableArray.CreateBuilder<ExcludedPosition>();
        var physicalOptions=new HashSet<(Guid Trade,Guid Binding)>();
        var cashOptions=new HashSet<(Guid Trade,Guid Binding)>();
        var optionBusinessDate=PublishedSchedules.ContextDate(exact);
        foreach(var source in await FuturesOptionPortfolio.Inputs(connection,database,frame,optionPositions,MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct))
        {
            optionSourceMarkets.Add((source.Data,source.Frame));
            var selected=MarketSnapshotBinding.Bind(source.Data.Snapshot(source.Frame),exact.ContextId!.Value,known);
            var options=await OptionMarket(connection,source.Data,source.Frame,selected,optionBusinessDate,source.Positions,policy,operation,workerVolSurfaces,volatilityDynamics,ct);
            optionMarkets.Add(options);allOptionExclusions.AddRange(options.Unvalued(source.Positions));
            var work=options.Work(source.Positions);
            optionWork=new(optionWork.Positions+work.Positions,optionWork.UniqueSeries+work.UniqueSeries,optionWork.SolvedSeries+work.SolvedSeries,
                optionWork.FallbackSeries+work.FallbackSeries,optionWork.CalibrationTreePrices+work.CalibrationTreePrices);
            ImmutableArray<PortfolioInputMarket> physicalInputs=[];
            if(policy.FuturesOptions?.Physical is not null)
                physicalOptions.UnionWith(FuturesOptionPhysicalPortfolio.LivePhysical(source.Positions,source.Data,selected.ValuationAt).Select(p=>(p.Trade,p.OptionBinding)));
            if(policy.FuturesOptions?.CashFunding is not null)
                cashOptions.UnionWith(FuturesOptionCashPortfolio.LiveCash(source.Positions,source.Data,selected.ValuationAt).Select(p=>(p.Trade,p.OptionBinding)));
            if(options.Portfolio(source.Positions,accounting?margins.Keys.Select(k=>k.TradeId).ToImmutableHashSet():null) is not {} portfolio)continue;
            if(policy.FuturesOptions?.Physical is {} physical)
            {
                var prepared=await FuturesOptionPhysicalPortfolio.Read(connection,database,source.Data,source.Frame,selected,exact,source.Positions,options,portfolio,physical,
                    MarketInputSelection.WithRoot(data,frame,supplemental),retainedGraphs is not null,ct);
                portfolio=prepared.Portfolio;physicalInputs=prepared.Inputs;instantDiscounts.AddRange(prepared.Discounts);
            }
            if(policy.FuturesOptions?.CashFunding is {} cashFunding)
            {
                var prepared=await FuturesOptionCashPortfolio.Read(connection,database,source.Data,source.Frame,selected,exact,source.Positions,options,portfolio,cashFunding,ct);
                portfolio=prepared.Portfolio;instantDiscounts.AddRange(prepared.Discounts);
            }
            materialized.Add(new(source.Data,source.Frame,selected,portfolio,FuturesOptionPositions.Measure){Trades=options.Trades(source.Positions),Options=source.Positions,Inputs=physicalInputs});
            var heads=source.Positions.ToDictionary(p=>p.Trade);
            foreach(var position in portfolio.Positions)
            {
                var head=heads[position.TradeId];var option=position.BindingId==head.OptionBinding;
                evidence.Add(new(position.TradeId,head.Revision,position.BindingId,position.ValuationId,position.ValuationId,position.BookId,
                    FuturesOptionPositions.Measure,head.Definition,int.Parse(head.Head.Text("publication_order"),CultureInfo.InvariantCulture),position.Quantity)
                {TradeReference=TradingReference.Trade(head.Head),InstrumentType=FuturesOptionPositions.Type,
                 InstrumentReference=TradingReference.Instrument(head.Head,option?"option_instrument_reference":"premium_instrument_reference")});
                if(option)optionModes=optionModes.Add((position.TradeId,position.BindingId),options.Mode(position.BindingId)!);
            }
        }
        if(policy.FuturesOptions?.Physical is {} optionPolicy&&!physicalOptions.SetEquals(optionPolicy.Options.Select(p=>(p.TradeId,p.BindingId))))
            throw new MarketDataException("physical_option_policy","Physical option models must cover exactly the live held physical-underlying bindings in this selected scope.");
        if(policy.FuturesOptions?.CashFunding is {} cashPolicy&&!cashOptions.SetEquals(cashPolicy.Options.Select(p=>(p.TradeId,p.BindingId))))
            throw new MarketDataException("cash_option_policy","Cash funding models must cover exactly the live held cash-underlying bindings in this selected scope.");
        var unvaluedOptions=allOptionExclusions.ToImmutable();
        if(optionExclusions.Length!=unvaluedOptions.Length||!optionExclusions.ToHashSet().SetEquals(unvaluedOptions))
            throw optionExclusions.IsEmpty&&retainedGraphs is null&&unvaluedOptions.Length>0?new MarketDataException(unvaluedOptions[0].Reason,"An option position has no value at the selected close.")
                :new MarketDataException("risk_contract","A risk run leaves out exactly the option positions the selected close cannot value.");
        if(selection is not null&&!selection.Ids.IsSubsetOf(evidence.Select(p=>p.TradeId).Concat(excluded.Select(p=>p.TradeId)).ToImmutableHashSet()))
            throw new MarketDataException("risk_trade_scope","Every selected trade must have its held bindings or explicit valuation exclusions in this retained context.");
        if(materialized.Count==0)throw new MarketDataException("risk_position",excluded.IsEmpty?"The selected books have no financial holdings to revalue.":
            "No held position in the selected scope is qualified for this risk calculation.");
        if(evidence.Select(p=>(p.Owner,p.BindingId)).Distinct().Count()!=evidence.Count)
            throw new MarketDataException("risk_contract","Every held binding must belong to exactly one market and valuation measure.");
        if(policy.NativeFutures?.Economic is {} full)
        {
            var physical=materialized.SelectMany(m=>m.Trades).SelectMany(t=>t.Instruments.Where(h=>h.Instrument is FuturesContract&&FuturesMarginPortfolio.RequiresPhysicalBasis(
                FuturesExecution.Require(h).MarketBinding,margins[new(t.Id,h.Id)].State.Status))
                .Select(h=>(t.Id,h.Id))).ToHashSet();
            if(!physical.SetEquals(full.Physical.Select(p=>(p.TradeId,p.BindingId))))
                throw new MarketDataException("portfolio_policy","Physical valuation settings must name exactly the unfinished physical futures in this selected scope.");
        }
        var inputMarkets=ImmutableArray.CreateBuilder<PortfolioInputMarket>();
        foreach(var group in materialized.SelectMany(m=>m.Inputs).GroupBy(m=>m.Snapshot.Definitions).OrderBy(g=>g.Key.RevisionId))
        {
            var first=group.First();
            if(group.Any(m=>!m.Snapshot.HasSameInputs(first.Snapshot)))throw new MarketDataException("portfolio_context","A linked asset market requires one original exact source selection.");
            var dependencies=group.SelectMany(m=>m.Dependencies).Distinct().OrderBy(d=>d.Curve.Code,StringComparer.Ordinal).ThenBy(d=>d.Contract.Id).ToImmutableArray();
            var retained=retainedGraphs?.SingleOrDefault(g=>g.RevisionId==first.Snapshot.Definitions.RevisionId);
            if(retainedGraphs is not null&&retained is null)throw new MarketDataException("risk_graph_manifest","The retained job omitted its required asset input graph.");
            var prepared=await CustomCurves.PrepareMarket(connection,database,first.Data,first.Frame,first.Snapshot,exact,[],dependencies,
                CustomCurves.MarketPreparation.ScenarioUniverse,ct,retained,calculationContext:CustomCurves.CompleteContext(first.Frame,first.Snapshot,exact));
            inputMarkets.Add(first with{Market=prepared,Dependencies=dependencies});
        }
        var markets=ImmutableArray.CreateBuilder<MarketPartition>();
        foreach(var group in materialized.GroupBy(m=>m.Snapshot.Definitions).OrderBy(g=>g.Key.RevisionId))
        {
            var first=group.First();
            var portfolios=group.Select(m=>m.Portfolio).ToImmutableArray();
            var instruments=ValuationPortfolio.DistinctInstruments(portfolios);
            var dependencies=portfolios.SelectMany(p=>p.Declare(first.Snapshot)).SelectMany(c=>c.Dependencies)
                .Concat(inputMarkets.Where(m=>m.Snapshot.Definitions==first.Snapshot.Definitions).SelectMany(m=>m.Dependencies)).Distinct().ToImmutableArray();
            var retained=retainedGraphs?.SingleOrDefault(g=>g.RevisionId==first.Snapshot.Definitions.RevisionId);
            if(retainedGraphs is not null&&retained is null)throw new MarketDataException("risk_graph_manifest","The job omitted a required connected market manifest.");
            // Demand belongs to each trade binding: a paid clone cannot remove
            // the observations still needed by another holder of the same side.
            var activePrices=SwapPrices(swaps.Where(holding=>holding.Snapshot.Definitions==first.Snapshot.Definitions))
                .AddRange(gas.Where(market=>market.Snapshot.Definitions==first.Snapshot.Definitions).SelectMany(market=>market.ActivePrices))
                .AddRange(lng.Where(market=>market.Snapshot.Definitions==first.Snapshot.Definitions).SelectMany(market=>market.ActivePrices))
                .AddRange(crude.Where(market=>market.Snapshot.Definitions==first.Snapshot.Definitions).SelectMany(market=>market.ActivePrices))
                .Distinct().ToImmutableArray();
            var connected=await CustomCurves.PrepareMarket(connection,database,first.Data,first.Frame,first.Snapshot,exact,instruments,dependencies,CustomCurves.MarketPreparation.ScenarioUniverse,ct,retained,activePrices,operation?.Histories,
                calculationContext:materialized.Any(m=>m.Measure==FuturesEconomicValuationPolicy.Version||!m.Portfolio.Setup.PhysicalOptionValueBindings.IsEmpty)
                    ?CustomCurves.CompleteContext(first.Frame,first.Snapshot,exact):null,
                linkedMarkets:[..inputMarkets.Where(m=>m.Snapshot.Definitions!=first.Snapshot.Definitions).Select(m=>m.Market)],
                volatilityDynamics:volatilityDynamics);
            var exerciseMarkets=gas.Where(g=>g.Snapshot.Definitions==first.Snapshot.Definitions&&!g.ExerciseHoldings.IsEmpty).ToArray();
            if(exerciseMarkets.Length!=0)
            {
                var basis=connected.Valuation.ProgramMarket(connected.Bindings,connected.Authority,ct);
                var calls=exerciseMarkets.Sum(g=>g.QualifyExercise(basis,ct));
                materializationWork=materializationWork with{UnitPricerCalls=materializationWork.UnitPricerCalls+calls};
                materializationScenarios++;
            }
            markets.Add(new(first.Data,first.Frame,first.Snapshot,
                RiskEngine.PrepareConnected(connected.Valuation,connected.Bindings,portfolios,connected.Authority,ct),
                group.Select(m=>m.Measure).ToImmutableArray(),connected.Evidence,connected.Preparation){InputMarket=connected});
        }
        foreach(var input in inputMarkets.Where(i=>!markets.Any(m=>m.Snapshot.Definitions==i.Snapshot.Definitions)))
            markets.Add(new(input.Data,input.Frame,input.Snapshot,RiskEngine.PrepareConnectedInputs(input.Market.Valuation,input.Market.Bindings,input.Dependencies,input.Market.Authority,ct),
                [],input.Market.Evidence,input.Market.Preparation){InputMarket=input.Market});
        if(retainedGraphs is not null&&retainedGraphs.Value.Length!=markets.Count)
            throw new MarketDataException("risk_graph_manifest","The admitted graph set differs from the held projection set.");
        var discountInputs=SwapStore.DiscountEvidence(swaps).AddRange(optionMarkets.SelectMany(m=>m.DiscountInputs));
        if(excluded.Length!=futureExclusions.Length+swapExclusions.Length+gasExclusions.Count+(optionMarkets.Count==0?0:optionExclusions.Length))
            throw new MarketDataException("risk_contract","Every retained exclusion must be consumed by its held-position loader.");
        return new(snapshot.Id,exact,policy,markets.ToImmutable(),evidence.ToImmutable(),discountInputs,excluded)
            {MaterializationWork=materializationWork,MaterializationScenarioCount=materializationScenarios,Ppas=[..ppas.Select(p=>p.Prepared)],
             Options=optionMarkets.Count==0?null:new(optionMarkets.ToImmutable()),OptionWork=optionMarkets.Count==0?null:optionWork,OptionModes=optionModes,
             OptionSourceMarkets=optionSourceMarkets.ToImmutable(),
             InstantDiscountInputs=instantDiscounts.ToImmutable(),FuturesMargin=margins.ToImmutable(),Sources=materialized.ToImmutableArray(),InputMarkets=inputMarkets.ToImmutable(),OwnedGas=ownedGas,
             OpeningScope=new(data,frame,snapshot,bookIds,selection is null){SelectedTrades=selection?.Ids.ToImmutableArray()}};
    }
    // The option market of the held options, calibrated once per operation: a retried preparation reuses its calibration.
    private async Task<FuturesOptionMarket> OptionMarket(NpgsqlConnection connection,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        DateOnly businessDate,ImmutableArray<FuturesOptionPosition> positions,PortfolioValuationPolicy policy,PreparationScope? operation,
        ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerVolSurfaces,string? volatilityDynamics,CancellationToken ct)
    {
        if(operation is not null&&operation.Options.TryGetValue(data.DefinitionRevision,out var prepared))
        {
            static IEnumerable<(Guid,int,Guid,Guid,ExactDecimal,ExactDecimal)> Coordinates(ImmutableArray<FuturesOptionPosition> rows)=>
                rows.OrderBy(p=>p.Trade).Select(p=>(p.Trade,p.Revision,p.OptionBinding,p.PremiumBinding,p.OpenLots,p.PremiumQuantity));
            if(!prepared.Snapshot.HasSameInputs(snapshot)||!Coordinates(prepared.Positions).SequenceEqual(Coordinates(positions)))
                throw new MarketDataException("portfolio_context","Option calibration belongs to one exact market input selection and held scope.");
            return prepared.Market;
        }
        var market=await FuturesOptionPortfolio.Prepare(connection,database.Manifest.CatalogId,data,frame,snapshot,positions,
            policy.FuturesOptions??throw new MarketDataException("option_policy","Books holding futures options require an explicit futures-option valuation policy."),ct,
            businessDate,workerVolSurfaces,volatilityDynamics);
        if(operation is not null)operation.Options.Add(data.DefinitionRevision,(snapshot,positions,market));
        return market;
    }
    internal async Task<ImmutableArray<SwapStore.ResolvedSwapHolding>> ReuseSwapHoldings(NpgsqlConnection connection,
        ImmutableArray<SwapStore.ResolvedSwapHolding> holdings,ImmutableArray<Guid> bookIds,ImmutableArray<ExcludedPosition> excluded,
        ScheduleContext context,DateTimeOffset at,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();var exact=PinnedContext.Exact(context);
        var books=await BookScope.Read(connection,database.Manifest.CatalogId,ct);BookScope.Validate(books,bookIds,[]);
        if(holdings.IsDefault||holdings.Any(holding=>!bookIds.Contains(holding.Row.Id("book_id"))||
            holding.Frame.ContextId!=exact.ContextId||holding.Frame.At!=at||holding.Snapshot.ValuationAt!=at))
            throw new MarketDataException("portfolio_context","Reused holdings require their exact certified frame and selected books.");
        var kept=ExcludedPosition.Keep([..holdings.Select(holding=>holding.Row)],excluded)
            .Select(row=>(row.Id("trade_id"),row.Id("binding_id"))).ToHashSet();
        var schedules=new RetainedScheduleStore(database);
        foreach(var instrument in holdings.Select(holding=>holding.Instrument).DistinctBy(instrument=>instrument.Id))
            await schedules.RequireCurrent(connection,instrument,exact.ContextId!.Value,at,ct);
        return [..holdings.Where(holding=>kept.Contains((holding.Row.Id("trade_id"),holding.Row.Id("binding_id"))))];
    }

    private static ValuationPortfolio SwapPortfolio(ImmutableArray<SwapStore.ResolvedSwapHolding> holdings)
    {
        var trades=SwapTrades(holdings);
        return ValuationPortfolio.FromTrades(trades,
            new(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,null)
            {InstrumentDiscounting=holdings.Where(holding=>holding.Settlement is null).DistinctBy(holding=>holding.Instrument.Id)
                .ToImmutableDictionary(holding=>holding.Instrument.Id,holding=>holding.Discounting),
             BindingStates=holdings.Where(holding=>holding.Settlement is not null).ToImmutableDictionary(
                holding=>new MeasureBinding(holding.Row.Id("trade_id"),holding.Row.Id("binding_id")),
                holding=>(IBindingValuationState)new SwapBindingValuation(holding.Settlement!,holding.Discounting,holding.Row.Id("book_id")))});
    }
    private static ImmutableArray<Trade> SwapTrades(ImmutableArray<SwapStore.ResolvedSwapHolding> holdings)=>
        [..holdings.GroupBy(holding=>holding.Row.Id("trade_id")).Select(group=>new Trade(group.Key,group.First().Row.Id("book_id"),
            [..group.Select(holding=>new TradeInstrument(holding.Row.Id("binding_id"),holding.Instrument,holding.Quantity))]))];
    private static ImmutableArray<SchedulePriceTerm> SwapPrices(IEnumerable<SwapStore.ResolvedSwapHolding> holdings)=>
        holdings.SelectMany(holding=>holding.Settlement?.RequiredPrices(holding.Instrument)??
            holding.Instrument.Sides.SelectMany(member=>((SidePaymentSchedule)member.Side.GenerateSchedule()).Payments)
                .SelectMany(payment=>payment.Prices).ToImmutableArray()).Distinct().ToImmutableArray();

    public static PortfolioValuationResult Calculate(Prepared prepared,ImmutableArray<PortfolioCurveBump> bumps,
        ImmutableArray<PortfolioCurveShift> stress,RiskDetail detail,CancellationToken ct)
        =>Calculate(prepared,bumps,stress,[],[],detail,ct);

    public static PortfolioValuationResult Calculate(Prepared prepared,ImmutableArray<PortfolioCurveBump> bumps,
        ImmutableArray<PortfolioCurveShift> stress,ImmutableArray<PortfolioVolSurfaceBump> volatilityBumps,
        ImmutableArray<PortfolioVolSurfaceShift> volatilityStress,RiskDetail detail,CancellationToken ct)
    {
        // The preparation admitted its policy for its own operation; the bumps here are the ones that operation sized.
        ct.ThrowIfCancellationRequested();ValidatePolicy(prepared.Policy,curveDefaults:true);
        if(!bumps.IsDefault&&!volatilityBumps.IsDefault)RequireWork(prepared,bumps,volatilityBumps);
        if(bumps.IsDefault||stress.IsDefault||volatilityBumps.IsDefault||volatilityStress.IsDefault||!Enum.IsDefined(detail)||prepared.Markets.IsDefaultOrEmpty)
            throw new MarketDataException("risk_contract","Supply explicit scenarios, detail and complete prepared market partitions.");
        if(bumps.Any(b=>b is null||b.Axis is null||b.Size.CompareTo(default)<=0)||
            stress.Any(s=>s is null||s.Axis is null||s.Size==default)||bumps.Select(b=>b.Axis.Id).Distinct().Count()!=bumps.Length)
            throw new MarketDataException("risk_bump","Select unique exact curve coordinates with positive bumps or nonzero signed stress shifts.");
        var one=ExactDecimal.Parse("1");var negOne=ExactDecimal.Parse("-1");
        if(volatilityBumps.Any(b=>b is null||b.Target is null||b.Target.SurfaceRevisionId==Guid.Empty||b.Size.CompareTo(default)<=0||b.Size.CompareTo(one)>=0||
            !(b.Basis==VolSurfaceShockDefault.Absolute&&b.Convention==ConnectedVolatilityBump.AbsoluteConvention||
              b.Basis==VolSurfaceShockDefault.Relative&&b.Convention==ConnectedVolatilityBump.RelativeConvention))||
            volatilityBumps.Select(b=>b.Id).Distinct(StringComparer.Ordinal).Count()!=volatilityBumps.Length)
            throw new MarketDataException("risk_bump","Select distinct bound volatility surfaces per basis with positive bumps below 1 and matching symmetric conventions.");
        if(volatilityStress.Any(s=>s is null||s.Target is null||s.Target.SurfaceRevisionId==Guid.Empty||s.Size==default||
            !(s.Convention==VolatilityShift.ParentAdditive||s.Convention==VolatilityShift.ParentMultiplicative&&s.Size.CompareTo(negOne)>0)))
            throw new MarketDataException("risk_stress","Select bound volatility surfaces with nonzero additive or multiplicative (> -1) shifts.");
        PortfolioRiskAxis Canonical(PortfolioRiskAxis axis)
        {
            var resolved=CurveRiskAxes.Resolve(prepared,axis.Request,ct);
            if(resolved.Id!=axis.Id||resolved.Market!=axis.Market||resolved.Unit!=axis.Unit||!resolved.Points.SequenceEqual(axis.Points))
                throw new MarketDataException("risk_factor","Every selected coordinate must match the exact prepared financial market.");
            return resolved;
        }
        bumps=bumps.Select(b=>b with{Axis=Canonical(b.Axis)}).ToImmutableArray();
        stress=stress.Select(s=>s with{Axis=Canonical(s.Axis)}).ToImmutableArray();
        var runs=prepared.Markets.Select(m=>Run(m,bumps,stress,volatilityBumps,volatilityStress,prepared.Policy.RiskNumericalPolicy,detail,ct)).ToImmutableArray();
        var groups=runs.SelectMany(r=>r.Groups.Select((g,n)=>(Measure:r.Market.Measures[n],Group:g))).ToImmutableArray();
        var totals=groups.SelectMany(g=>g.Group.BaseValues.Select(v=>new PortfolioTotal(g.Measure,v.BookId,v.Value){UnassessedDays=v.UnassessedDays}))
            .GroupBy(v=>(v.Measure,v.BookId,v.Value.Currency)).Select(g=>new PortfolioTotal(g.Key.Measure,g.Key.BookId,g.Select(v=>v.Value).Aggregate((a,b)=>a.Add(b))){UnassessedDays=g.Sum(v=>v.UnassessedDays)}).ToImmutableArray();
        var holdingRisk=ImmutableArray.CreateBuilder<PortfolioHoldingRisk>();
        var totalsRisk=ImmutableArray.CreateBuilder<PortfolioFactorRisk>();
        foreach(var bump in bumps)
        {
            ct.ThrowIfCancellationRequested();
            var contributions=new List<(string Measure,Guid Book,ExactDealRiskValues Values)>();
            foreach(var (measure,group) in groups)
            {
                var factor=group.Factors.SingleOrDefault(f=>f.AxisId==bump.Axis.Id);
                if(factor is null)
                {
                    contributions.AddRange(group.BaseValues.Select(v=>(measure,v.BookId,Unchanged(v.Value,bump))));
                    holdingRisk.AddRange(group.BasePositions.Select(p=>new PortfolioHoldingRisk(measure,bump.Axis.Id,
                        new(p.TradeId,p.BindingId,p.BookId,p.ValuationId,Unchanged(p.Value,bump))
                        {UnassessedDays=p.UnassessedDays,Owner=p.Owner,Components=[..p.Components.Select(c=>new ComponentRiskValues(c.Name,c.Value,c.Value,c.Value))],
                         Entries=[..p.Entries.Select(e=>new EntryRiskValues(e.Slot,e.Value,e.Value,e.Value){UnassessedDays=e.UnassessedDays,MissingAssessments=e.MissingAssessments,UpMissingAssessments=e.MissingAssessments,DownMissingAssessments=e.MissingAssessments})],
                         ExerciseGroups=[..p.ExerciseGroups.Select(g=>new ExerciseGroupRiskValues(g.Group,g.Value,g.Value,g.Value))],
                         QuantitySwing=p.QuantitySwing is {} swing?(swing,swing,swing):null,
                         GroupValues=p.GroupValues.IsEmpty?null:new(p.GroupValues,p.GroupValues,p.GroupValues)})));
                }
                else
                {
                    contributions.AddRange(factor.Totals.Select(t=>(measure,t.BookId,t.Values)));
                    holdingRisk.AddRange(factor.Positions.Select(p=>new PortfolioHoldingRisk(measure,bump.Axis.Id,p)));
                }
            }
            foreach(var group in contributions.GroupBy(v=>(v.Measure,v.Book,v.Values.Base.Currency)))
            {
                var value=group.Select(v=>v.Values).Aggregate(Add);
                totalsRisk.Add(new(group.Key.Measure,group.Key.Book,group.Key.Currency,bump.Axis.Id,value.Up,value.Down,value.UpPnl,value.DownPnl,value.Delta,value.Gamma));
            }
        }
        var volHoldingRisk=ImmutableArray.CreateBuilder<PortfolioVolatilityHoldingRisk>();
        var volTotalsRisk=ImmutableArray.CreateBuilder<PortfolioVolatilityFactorRisk>();
        foreach(var bump in volatilityBumps)
        {
            ct.ThrowIfCancellationRequested();
            var contributions=new List<(string Measure,Guid Book,ExactVolatilityRiskValues Values)>();
            foreach(var (measure,group) in groups)
            {
                var factor=group.VolatilityFactors.SingleOrDefault(f=>f.FactorId==bump.Id);
                if(factor is null)
                {
                    contributions.AddRange(group.BaseValues.Select(v=>(measure,v.BookId,UnchangedVolatility(v.Value,bump))));
                    volHoldingRisk.AddRange(group.BasePositions.Select(p=>new PortfolioVolatilityHoldingRisk(measure,bump.Id,
                        new(p.TradeId,p.BindingId,p.BookId,p.ValuationId,UnchangedVolatility(p.Value,bump))
                        {UnassessedDays=p.UnassessedDays,Owner=p.Owner})));
                }
                else
                {
                    contributions.AddRange(factor.Totals.Select(t=>(measure,t.BookId,t.Values)));
                    volHoldingRisk.AddRange(factor.Positions.Select(p=>new PortfolioVolatilityHoldingRisk(measure,bump.Id,p)));
                }
            }
            foreach(var group in contributions.GroupBy(v=>(v.Measure,v.Book,v.Values.Base.Currency)))
            {
                var value=group.Select(v=>v.Values).Aggregate(AddVolatility);
                volTotalsRisk.Add(new(group.Key.Measure,group.Key.Book,group.Key.Currency,bump.Id,value.Up,value.Down,value.UpPnl,value.DownPnl,value.Sensitivity));
            }
        }
        var combined=CombineWork(prepared,runs.Select(r=>r.Work),1+2*(bumps.Length+volatilityBumps.Length));
        ct.ThrowIfCancellationRequested();
        return new(prepared.SnapshotId,prepared.Context,prepared.Policy,ModelContracts(groups.SelectMany(g=>g.Group.Contracts)),prepared.Positions,
            bumps.Select(b=>new PortfolioFactor(runs.Single(r=>r.Market.Snapshot.Definitions==b.Axis.Market).Axes[b.Axis.Id],b.Size)).ToImmutableArray(),totals,totalsRisk.ToImmutable(),combined)
        {
            DiscountInputs=prepared.DiscountInputs.AddRange(prepared.Ppas.SelectMany(ppa=>PpaReads.DiscountInputs(ppa.Portfolio.Setup.InstrumentDiscounting))),InstantDiscountInputs=prepared.InstantDiscountInputs,Detail=detail,
            PpaReceipts=[..prepared.Ppas.Select(p=>p.Receipt)],PpaMeasures=[..groups.Where(g=>g.Measure==PpaMeasure).SelectMany(g=>g.Group.Measures)],
            ConnectedScenarios=runs.Select(r=>r.Connected).ToImmutableArray(),
            BasePositions=groups.SelectMany(g=>g.Group.BasePositions.Select(p=>new PortfolioHoldingValue(g.Measure,p))).ToImmutableArray(),HoldingRisk=holdingRisk.ToImmutable(),
            VolatilityFactors=volatilityBumps,VolatilityRisk=volTotalsRisk.ToImmutable(),VolatilityHoldingRisk=volHoldingRisk.ToImmutable()
        };
    }
    internal static RiskWork CombineWork(Prepared prepared,IEnumerable<RiskWork> parts,int scenarios)
    {
        var work=parts.ToArray();
        return new RiskWork(work.Sum(w=>w.PositionCount),work.Sum(w=>w.UniqueValuations),work.Sum(w=>w.UniqueMarketContracts),scenarios,
            work.Sum(w=>w.UnitPricerCalls),work.Sum(w=>w.RebuiltCurveNodes)+prepared.MaterializationWork.RebuiltCurveNodes,
            work.Sum(w=>w.ReusedCurveNodes)+prepared.MaterializationWork.ReusedCurveNodes)
            {PreparationUnitPricerCalls=work.Sum(w=>w.PreparationUnitPricerCalls)+prepared.MaterializationWork.UnitPricerCalls,
             CurveGraphEvaluatedNodes=work.Sum(w=>w.CurveGraphEvaluatedNodes),CurveGraphReusedReads=work.Sum(w=>w.CurveGraphReusedReads),
             UniqueInstruments=work.Sum(w=>w.UniqueInstruments),VolumeComputations=work.Sum(w=>w.VolumeComputations),
             UniqueSideCalculations=work.Sum(w=>w.UniqueSideCalculations),ResolvedCurveMonths=work.Sum(w=>w.ResolvedCurveMonths),
             ReusedCurveMonths=work.Sum(w=>w.ReusedCurveMonths),CalibratedBlocks=work.Sum(w=>w.CalibratedBlocks),ReusedBlocks=work.Sum(w=>w.ReusedBlocks),
             QuantityApplications=work.Sum(w=>w.QuantityApplications),PreparationScenarioCount=work.Sum(w=>w.PreparationScenarioCount)+prepared.MaterializationScenarioCount,
             RowEvaluations=work.Sum(w=>w.RowEvaluations),ScheduleGraphEvaluatedNodes=work.Sum(w=>w.ScheduleGraphEvaluatedNodes),ScheduleGraphReusedReads=work.Sum(w=>w.ScheduleGraphReusedReads)};
    }
    internal static void RequireWork(Prepared prepared,ImmutableArray<PortfolioCurveBump> bumps)
        =>RequireWork(prepared,bumps,[]);
    internal static void RequireWork(Prepared prepared,ImmutableArray<PortfolioCurveBump> bumps,ImmutableArray<PortfolioVolSurfaceBump> volatilityBumps)
    {
        if(bumps.Any(bump=>bump is null||bump.Axis is null))throw new MarketDataException("risk_bump","Supply explicit scenario axes.");
        if(prepared.Ppas.IsEmpty)return;
        var totalBumps=bumps.Length+(volatilityBumps.IsDefault?0:volatilityBumps.Length);
        var ppaIds=prepared.Ppas.SelectMany(p=>p.Portfolio.Positions.Select(pos=>pos.ValuationId)).ToHashSet();
        var ppasAffectedByVol=!volatilityBumps.IsDefaultOrEmpty&&prepared.Markets.SelectMany(m=>m.Connected.UnitContracts)
            .Any(c=>ppaIds.Contains(c.Id)&&!c.Volatility.IsEmpty);
        if(!ppasAffectedByVol&&CanCountNativeWork(bumps))
        {
            var work=prepared.Markets.Select(market=>NativeWork(market.Connected,
                [..bumps.Where(bump=>CurveRiskAxes.InMarket(bump.Axis,market,default) is not null).Select(bump=>bump.Axis.Quote!.Input)]));
            CloseRiskAdmission.RequireRowScenarios(work.Sum(item=>item.RowScenarios),totalBumps);
        }
        else RequireWork(prepared,totalBumps);
    }
    internal static bool CanCountNativeWork(ImmutableArray<PortfolioCurveBump> bumps)=>
        bumps.All(bump=>bump.Axis.Coordinate==CurveShockCoordinate.MarketQuote&&bump.Axis.Quote is not null)&&
        bumps.Select(bump=>(bump.Axis.Market,bump.Axis.Quote!.Input)).Distinct().Count()==bumps.Length;
    internal static (long Rows,long RowScenarios) NativeWork(PreparedConnectedPortfolioRisk market,ImmutableArray<InputKey> selected)=>
        RiskEngine.IntervalWork(market,[..selected.Where(input=>market.Factors.Any(factor=>factor.Input==input))]);
    internal static void RequireWork(Prepared prepared,int bumps)
    {
        if(!prepared.Ppas.IsEmpty)CloseRiskAdmission.RequireRowScenarios(checked(prepared.PpaRows*(1+2L*bumps)),bumps);
    }
    internal static ImmutableArray<UnitPricingContract> ModelContracts(IEnumerable<UnitPricingContract> contracts) =>
        contracts.GroupBy(c=>c.Id).Select(g=>
        {
            var first=g.First();
            if(g.Any(c=>c.ModelVersion!=first.ModelVersion||c.Quantity!=first.Quantity||c.Currency!=first.Currency||
                c.ScheduleIdentity!=first.ScheduleIdentity||!c.SettlementProjections.SequenceEqual(first.SettlementProjections)))
                throw new MarketDataException("portfolio_model_receipt","One instrument receipt requires consistent model, quantity and currency lineage across every binding scope.");
            return first with{Dependencies=g.SelectMany(c=>c.Dependencies).Distinct().ToImmutableArray()};
        }).ToImmutableArray();

    private sealed record GroupResult(ImmutableArray<UnitPricingContract> Contracts,ImmutableArray<BookCurrencyValue> BaseValues,
        ImmutableArray<ExactRiskPositionValue> BasePositions,ImmutableArray<FactorResult> Factors,
        ImmutableArray<VolatilityFactorResult> VolatilityFactors,ImmutableArray<BookValueMeasures> Measures);
    private sealed record FactorResult(string AxisId,ImmutableArray<ExactRiskBookTotal> Totals,ImmutableArray<ExactRiskPositionResult> Positions);
    private sealed record VolatilityFactorResult(string FactorId,ImmutableArray<ExactVolatilityRiskBookTotal> Totals,ImmutableArray<ExactVolatilityRiskPositionResult> Positions);
    private sealed record MarketResult(MarketPartition Market,ImmutableArray<GroupResult> Groups,RiskWork Work,
        PortfolioConnectedScenario Connected,ImmutableDictionary<string,PortfolioRiskAxis> Axes);
    internal static ImmutableDictionary<InputKey,CurveShockTarget> QuoteTargets(ConnectedScenario scenario)=>scenario.Plan.Points.Values
        .Where(p=>p.Expression is ConnectedSource{Input.Use:InputUse.Variable})
        .OrderBy(p=>p.Key.Curve.Revision.RevisionId).ThenBy(p=>p.Key.Curve.Code,StringComparer.Ordinal).ThenBy(p=>p.Key.PointId).GroupBy(p=>((ConnectedSource)p.Expression).Input)
        .ToImmutableDictionary(g=>g.Key,g=>(CurveShockTarget)new PointCurveTarget(
            g.First().Key.Curve,[g.First().Key.PointId]));
    private static MarketResult Run(MarketPartition market,ImmutableArray<PortfolioCurveBump> bumps,ImmutableArray<PortfolioCurveShift> stress,
        ImmutableArray<PortfolioVolSurfaceBump> volatilityBumps,ImmutableArray<PortfolioVolSurfaceShift> volatilityStress,
        string policy,RiskDetail detail,CancellationToken ct)
    {
        var connected=market.Connected;
        foreach(var shift in stress)
            if(CurveRiskAxes.InMarket(shift.Axis,market,ct) is {} axis)
                connected=RiskEngine.WithShifts(connected,[new(axis.Coordinate,axis.Target,axis.Unit,shift.Size,CurveShift.ParentAdditive)],ct);
        var declaredSurfaces=connected.UnitContracts.SelectMany(c=>c.Volatility).Where(v=>v.SurfaceId is not null).Select(v=>v.SurfaceId!.Value).ToHashSet();
        foreach(var shift in volatilityStress)
            if(shift.Target.DefinitionRevisionId==market.Snapshot.Definitions.RevisionId&&declaredSurfaces.Contains(shift.Target.SurfaceRevisionId))
                connected=RiskEngine.WithLayer(connected,[],null,[shift.ToShift()],ct);
        var selected=bumps.Select(b=>CurveRiskAxes.InMarket(b.Axis,market,ct) is {} axis?b with{Axis=axis}:null).OfType<PortfolioCurveBump>().ToImmutableArray();
        var selectedVol=volatilityBumps.Where(b=>b.Target.DefinitionRevisionId==market.Snapshot.Definitions.RevisionId&&declaredSurfaces.Contains(b.Target.SurfaceRevisionId)).ToImmutableArray();
        var scenario=connected.Scenario;
        var axes=selected.ToImmutableDictionary(b=>b.Axis.Id,b=>b.Axis.Quote is {} quote?
            b.Axis with{Quote=quote with{BaseValue=scenario.Price(b.Axis.Points.First(p=>scenario.Plan.Points[p].Expression is ConnectedSource source&&source.Input==quote.Input),ct).ToUnitPriceExact().Value}}:b.Axis);
        var run=RiskEngine.CalculateExact(connected,
            selected.Select(b=>new ConnectedRiskBump(b.Axis.Coordinate,b.Axis.Target,b.Axis.Unit,b.Size,ConnectedRiskBump.Convention)).ToImmutableArray(),
            selectedVol.Select(b=>b.ToConnected()).ToImmutableArray(),policy,ct,detail);
        var groups=run.Groups.Select(g=>new GroupResult(g.Contracts,g.BaseValues,g.BasePositions,
            g.Factors.Select((f,n)=>new FactorResult(selected[n].Axis.Id,f.Totals,f.Positions)).ToImmutableArray(),
            g.VolatilityFactors.Select((f,n)=>new VolatilityFactorResult(selectedVol[n].Id,f.Totals,f.Positions)).ToImmutableArray(),
            g.BaseMeasures)).ToImmutableArray();
        var work=Work(run.Work,run.GraphWork);
        return new(market,groups,work,new(market.Snapshot.Definitions,scenario.Plan.ManifestId,scenario.Id,scenario.ParentId,scenario.Depth,run.GraphWork,market.Preparation),axes);
    }
    internal static RiskWork Work(ConnectedRiskWork w,GraphWork graph)
    {
        return new RiskWork(w.PositionCount,w.UniqueValuations,w.UniqueMarketContracts,w.ScenarioCount,w.UnitPricerCalls,0,0)
            {CurveGraphEvaluatedNodes=graph.EvaluatedNodes,CurveGraphReusedReads=graph.ReusedReads,
             UniqueInstruments=w.UniqueInstruments,VolumeComputations=w.VolumeComputations,
             UniqueSideCalculations=w.UniqueSideCalculations,ResolvedCurveMonths=w.ResolvedCurveMonths,ReusedCurveMonths=w.ReusedCurveMonths,
             CalibratedBlocks=w.CalibratedBlocks,ReusedBlocks=w.ReusedBlocks,
             QuantityApplications=w.QuantityApplications,PreparationScenarioCount=w.PreparationScenarioCount,
             RowEvaluations=w.RowEvaluations,ScheduleGraphEvaluatedNodes=w.ScheduleGraphEvaluatedNodes,ScheduleGraphReusedReads=w.ScheduleGraphReusedReads};
    }
    private static ExactDealRiskValues Unchanged(ExactMoney value,PortfolioCurveBump bump)
    {
        var zero=value.Subtract(value);
        return new(value,value,value,zero,zero,new(zero,new(value.Currency,bump.Axis.Unit,1)),new(zero,new(value.Currency,bump.Axis.Unit,2)));
    }
    private static ExactDealRiskValues Add(ExactDealRiskValues a,ExactDealRiskValues b)=>new(a.Base.Add(b.Base),a.Up.Add(b.Up),a.Down.Add(b.Down),
        a.UpPnl.Add(b.UpPnl),a.DownPnl.Add(b.DownPnl),new(a.Delta.Value.Add(b.Delta.Value),a.Delta.Unit),new(a.Gamma.Value.Add(b.Gamma.Value),a.Gamma.Unit));
    private static ExactVolatilityRiskValues UnchangedVolatility(ExactMoney value,PortfolioVolSurfaceBump bump)
    {
        var zero=value.Subtract(value);
        var connected=bump.ToConnected();
        return new(value,value,value,zero,zero,new(connected.Measure,zero,connected.FactorUnit,ExactDecimal.Parse("0.01")));
    }
    private static ExactVolatilityRiskValues AddVolatility(ExactVolatilityRiskValues a,ExactVolatilityRiskValues b)
    {
        if(a.Sensitivity.Measure!=b.Sensitivity.Measure||a.Sensitivity.FactorUnit!=b.Sensitivity.FactorUnit||a.Sensitivity.PerUnit!=b.Sensitivity.PerUnit)
            throw new MarketDataException("unit_mismatch","Cannot combine unlike volatility sensitivity measures or units.");
        return new(a.Base.Add(b.Base),a.Up.Add(b.Up),a.Down.Add(b.Down),a.UpPnl.Add(b.UpPnl),a.DownPnl.Add(b.DownPnl),
            a.Sensitivity with{Value=a.Sensitivity.Value.Add(b.Sensitivity.Value)});
    }
    private static PortfolioPositionEvidence Evidence(JsonElement row,RiskPosition position,string measure,string publication,string instrumentType)=>new(
        position.TradeId,int.Parse(row.Text("revision"),CultureInfo.InvariantCulture),position.BindingId,row.Id("instrument_id"),position.ValuationId,
        position.BookId,measure,row.Id("definition_revision_id"),int.Parse(row.Text(publication),CultureInfo.InvariantCulture),position.Quantity)
        {TradeReference=TradingReference.Trade(row),InstrumentReference=TradingReference.Instrument(row),InstrumentType=instrumentType};
}
