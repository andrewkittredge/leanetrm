using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Power;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TradingPnlRequest(FuturesReadRequest Opening,FuturesReadRequest Closing,ImmutableArray<Guid> BookIds,
    ImmutableArray<Guid> PortfolioIds,ImmutableArray<Guid>? TradeIds,string AccountingPolicy,string AttributionPolicy,string FactorPolicy,string? KnownAt,PnlTimeSelection Time,
    PnlBumpSelection? FactorBump)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public PnlKnowledgeSelection? Knowledge{get;init;}
    public PortfolioValuationPolicy? PricingPolicy{get;init;}
    public FxReportingSelection? Fx{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? VolatilityDynamics{get;init;}
}

// The price bump and the agreement of estimates that a request selects. Every member is stated: a null PriceSteps
// selects ticks alone, a missing one selects nothing.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PnlBumpSelection([property:JsonRequired]int Ticks,[property:JsonRequired]int? PriceSteps,[property:JsonRequired]string AbsoluteTolerance,
    [property:JsonRequired]string DeltaRelativeTolerance,[property:JsonRequired]string GammaRelativeTolerance);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PnlTimeSelection(string Mode,string Policy,ClockRule? Clock);

internal sealed class TradingPnlReport(PreviewDatabase database)
{
    // The factor policy: the request states its own bump, in trading ticks or in price steps where holdings declare one,
    // and the agreement its estimates must reach.
    internal const string SelectedBump="held_primitive_prices_selected_bump_central_v1";
    // What the page shows until the person changes it: two price steps where a holding declares one, one tick elsewhere,
    // and agreement within 0.000001 plus 15% of a delta or 10% of a gamma. One bump serves both Greeks: a delta's double
    // step errs about three times as far as its nominal, and an option bumped by another option's larger step has its
    // half step between its own bends. It is offered, never filled in: a request names its selection in full.
    internal static readonly PnlBumpSelection Offered=new(1,2,"0.000001","0.15","0.1");
    internal static PortfolioValuationPolicy NativePricing=>PortfolioRiskPreview.AccountingPricingPolicy with
    {
        FuturesConvention=FuturesEconomicValuationPolicy.Version,
        NativeFutures=new(FuturesMarginValuationPolicy.CurrencyDefault,RateDiscountTiming.Version)
            {Economic=new(FuturesEconomicValuationPolicy.Version,FuturesMarginValueBinding.FlatReference,[])}
    };
    internal static PortfolioValuationPolicy SurfaceBoundPricing=>NativePricing with
    {
        FuturesOptions=FuturesOptionValuationPolicy.SurfaceBound
    };
    // Requests predating native lifecycle selection retain their original explicit execution-measure contract.
    private static PortfolioValuationPolicy Pricing(TradingPnlRequest request)=>request.PricingPolicy??PortfolioRiskPreview.AccountingPricingPolicy;
    private const string Covered="Opening price delta and gamma for each held factor, and mixed gamma for factors one holding prices together.",
        Remaining="Unavailable estimates and time, volatility, discount, fixing, position and other effects remain in the explicit residual.",
        RemainingWithVolatility="Unavailable estimates and time, second-order volatility (vomma), discount, fixing, position and other effects remain in the explicit residual.";
    private static (string Formula,string Label)[] GreekLabels(string? dynamics)=>dynamics switch
    {
        VolSurfaceDynamics.StickyStrike=>[(RiskEngine.CentralDelta,"Sticky-strike delta"),(RiskEngine.CentralGamma,"Sticky-strike gamma"),
            (RiskEngine.CentralMixedGamma,"Sticky-strike cross-gamma"),(RiskEngine.CentralVega,"Fixed-strike vega")],
        VolSurfaceDynamics.StickyMoneynessModel=>[(RiskEngine.CentralDelta,"Sticky-moneyness delta"),(RiskEngine.CentralGamma,"Sticky-moneyness gamma"),
            (RiskEngine.CentralMixedGamma,"Sticky-moneyness cross-gamma"),(RiskEngine.CentralVega,"Fixed-moneyness vega")],
        _=>[(RiskEngine.CentralDelta,"Delta"),(RiskEngine.CentralGamma,"Gamma"),(RiskEngine.CentralMixedGamma,"Cross gamma")]
    };
    internal const string OneDay="one_calendar_day_model_decay_v1",Roll="opening_to_closing_clock_v1";
    private static readonly object[] TimeModes=[new{id=OneDay,label="One-day model decay"},new{id=Roll,label="Opening-to-closing time roll"}];
    // The clocks a request may name for one calendar day from a working snapshot, which has no close convention.
    internal static ClockRule[] Clocks()=>[new("UTC","fixed_offset",0,null,null),new("New York","iana",null,"America/New_York",TimeZoneDatabase.Installed().Version())];
    // What a request may select, with the bump the page offers and its bounds.
    internal static object Policies=>new{accounting=TradingPnlAccounting.Version1,attribution=TradingPnlAttribution.OpeningGreeks,
        attributions=new[]{TradingPnlAttribution.OpeningGreeks,TradingPnlAttribution.OpeningGreeksWithVolatility},
        volatilityAttribution=TradingPnlAttribution.OpeningGreeksWithVolatility,
        volatilityDynamicsChoices=new object[]{
            new{id=VolSurfaceDynamics.StickyStrike,label="Sticky strike (fixed-strike vega)"},
            new{id=VolSurfaceDynamics.StickyMoneynessModel,label="Sticky moneyness (fixed-moneyness vega)"}},
        factors=SelectedBump,
        pricingPolicy=NativePricing,surfaceBoundPricingPolicy=SurfaceBoundPricing,feePolicy=CommissionPnl.Policy,factorBump=new{offered=Offered,ticks=new{min=1,max=PnlFactorBump.MaximumTicks},priceSteps=PnlFactorBump.SelectablePriceSteps},
        timeModes=TimeModes,knowledgeModes=new[]{new{id=PnlKnowledge.Original,label="As known at each endpoint"},new{id=PnlKnowledge.Restated,label="Restated at one cutoff"}},
        clockPolicy=ClockChange.FrozenInputs,clocks=Clocks(),maxAxes=RiskEngine.MaxSensitivityAxes,coverage=Covered+" "+Remaining};
    // What one request selects: its bump, and the agreement its deltas and gammas must reach.
    internal sealed record FactorSelection(PnlFactorBump Bump,FiniteDifferenceTolerance Delta,FiniteDifferenceTolerance Gamma);
    internal static FactorSelection Select(TradingPnlRequest request)
    {
        if(request.FactorPolicy!=SelectedBump)throw Error("pnl_context","Select increasing closes, nondecreasing knowledge cutoffs and the explicit supported P&L policies.");
        return Select(request.FactorBump);
    }
    // A stated bump and agreement, as any consumer of the shared sampler selects them.
    internal static FactorSelection Select(PnlBumpSelection? selected)
    {
        if(selected is null)throw Error("pnl_factor_bump","Select the price bump and the agreement of estimates explicitly.");
        var bump=new PnlFactorBump(selected.Ticks,selected.PriceSteps);bump.Require();
        return new(bump,Agreement(selected.AbsoluteTolerance,selected.DeltaRelativeTolerance),Agreement(selected.AbsoluteTolerance,selected.GammaRelativeTolerance));
    }
    private static FiniteDifferenceTolerance Agreement(string? absolute,string? relative)
    {
        try
        {
            var tolerance=new FiniteDifferenceTolerance(ExactDecimal.Parse(absolute??""),ExactDecimal.Parse(relative??""));
            if(tolerance.Absolute.CompareTo(default)>=0&&tolerance.Relative.CompareTo(default)>=0&&tolerance.Relative.CompareTo(ExactDecimal.Parse("1"))<=0)return tolerance;
        }
        catch(MarketDataException e)when(e.Code is "numeric_format" or "numeric_range"){}
        throw Error("pnl_factor_bump","State the agreement of estimates as a nonnegative absolute tolerance and relative tolerances from 0 to 1.");
    }
    // What a report explains, in the words the page shows, with the bump and the agreement it used.
    internal static string Coverage(FactorSelection selection,string? volatilityDynamics=null)
    {
        var ticks=selection.Bump.Ticks==1?"1 trading tick":selection.Bump.Ticks+" trading ticks";
        var bumped=selection.Bump.PriceSteps is {} steps?
            $"Each factor is bumped by {steps} price steps where a holding that prices it declares a price step, and otherwise by {ticks}.":
            $"Each factor is bumped by {ticks}.";
        var covered=volatilityDynamics switch
        {
            VolSurfaceDynamics.StickyStrike=>"Opening sticky-strike price delta, gamma and mixed gamma, plus fixed-strike vega for surface-backed options.",
            VolSurfaceDynamics.StickyMoneynessModel=>"Opening sticky-moneyness price delta, gamma and mixed gamma, plus fixed-moneyness vega (net of opening smile slide) for surface-backed options.",
            _=>Covered
        };
        var remaining=volatilityDynamics is null?Remaining:RemainingWithVolatility;
        return $"{covered} {bumped} An estimate is used when its half, nominal and double steps agree within {selection.Delta.Absolute} plus {selection.Delta.Relative} of the nominal estimate for a delta and {selection.Gamma.Relative} for a gamma. {remaining}";
    }
    // The calendar clock one calendar day was counted on, and whose it is: the prior date's close convention's, or the one
    // the request named for a working snapshot. Its zone is its IANA zone, or its fixed offset from UTC.
    internal sealed record CalendarClock(string Source,string? Session,int? SessionVersion,string? Name,string? Calendar,ClockRule Rule,string Zone);
    // The instant the opening holdings are valued at for the time effect, with the clock one calendar day was counted on.
    internal sealed record TimeEffect(ClockChange Target,CalendarClock? Clock);
    // What a request decides by itself, before any endpoint is read: the roll to the closing instant, or one calendar day
    // on the clock it names. One calendar day starts at the prior date. A working snapshot has no convention, so its
    // request names the clock; a recorded close states its convention's calendar clock, so its request names none and
    // nothing is decided here. A clock is never taken from anywhere else.
    internal static TimeEffect? RequestTime(PnlTimeSelection selection,bool recordedPrior,DateTimeOffset from,DateTimeOffset to)
    {
        if(selection is null||selection.Policy!=ClockChange.FrozenInputs)throw Error("pnl_time_policy","Select the explicit frozen-input time convention.");
        return selection.Mode switch
        {
            Roll when selection.Clock is null=>new(new(to,selection.Policy),null),
            OneDay when recordedPrior&&selection.Clock is null=>null,
            OneDay when !recordedPrior&&selection.Clock is {} named=>OneCalendarDay(from,named,null),
            OneDay when recordedPrior=>throw Error("pnl_time_policy","The prior date is a recorded close: one calendar day is counted on its close convention's calendar clock. Name no clock."),
            OneDay=>throw Error("pnl_time_policy","The prior date is a working snapshot, which has no close convention. Name the calendar clock one calendar day is counted on."),
            _=>throw Error("pnl_time_policy","Choose one calendar day, or the roll to the closing instant, which takes no clock.")
        };
    }
    // One calendar day from a recorded prior close, on its convention's calendar clock.
    internal static TimeEffect ConventionTime(CloseConvention prior,DateTimeOffset from)=>OneCalendarDay(from,prior.Clock??
        throw Error("pnl_time_clock",$"The calendar clock of the prior date's close convention, {prior.Name}, cannot be read for this prior date and knowledge cutoff, so one calendar day cannot be counted. Choose the roll to the closing instant, or another prior date."),prior);
    private static TimeEffect OneCalendarDay(DateTimeOffset from,ClockRule rule,CloseConvention? prior)
    {
        var clock=PowerClock.FromRule(rule,TimeZoneDatabase.Installed());
        return new(ClockChange.NextCalendarDay(from,clock),
            new(prior is null?"request":"prior_close_convention",prior?.Session,prior?.SessionVersion,prior?.Name,prior?.Calendar,rule,ReferenceClockJson.Zone(rule)));
    }
    // A recorded close as a report states it: its convention and the business day it closes. A working snapshot states none.
    private static object? Close(Endpoint endpoint)=>endpoint.View.Frame.Close is {} close?
        new{session=close.Session,sessionVersion=close.SessionVersion,name=endpoint.Convention!.Name,businessDate=close.BusinessDate}:null;
    private sealed record Endpoint(TradingView View,CloseConvention? Convention,PnlAccountingPoint? Point,PortfolioValuation.Prepared? Prepared,
        ImmutableArray<RiskTradeChoice> Trades,ImmutableArray<Guid> Books,ImmutableArray<JsonElement> BookDescriptions,ImmutableArray<AccountingFlow> Cash,ImmutableArray<Guid>? CashTradeSelection,
        CommissionPnlPoint Commissions)
    {
        internal ImmutableDictionary<(Guid DefinitionId,int Version),VolSurfaceShockDefaultRevision> OpeningVolShocks{get;init;}
            =ImmutableDictionary<(Guid,int),VolSurfaceShockDefaultRevision>.Empty;
    }
    private sealed record Samples(PortfolioValuation.MarketPartition Market,ConnectedFiniteDifferenceRequest? Request);

    // What a request and its two frames decide by themselves: its policies, the order of its dates, its factor
    // selection, its trade and book selections and its time effect. A run refused here has captured and read nothing.
    internal static (FactorSelection Selection,TimeEffect? Time) Admit(TradingPnlRequest request,InputFrame opening,InputFrame closing)
    {
        VolSurfaceDynamics.ValidateOptional(request.VolatilityDynamics);
        if(request.VolatilityDynamics is not null)
        {
            if(Pricing(request).FuturesOptions?.ScenarioPolicy!=FuturesOptionPricing.SurfaceBoundScenarioPolicy)
                throw Error("vol_dynamics_policy",VolSurfaceBindingStore.Refusal("vol_dynamics_policy"));
            if(request.AccountingPolicy!=TradingPnlAccounting.Version1||request.AttributionPolicy!=TradingPnlAttribution.OpeningGreeksWithVolatility||opening.At>=closing.At)
                throw UnsupportedContext();
        }
        else if(request.AccountingPolicy!=TradingPnlAccounting.Version1||request.AttributionPolicy!=TradingPnlAttribution.OpeningGreeks||opening.At>=closing.At)
            throw UnsupportedContext();
        var selection=Select(request);
        PortfolioValuation.ValidatePolicy(Pricing(request));
        request.Fx?.Require();
        if(request.TradeIds is {} ids&&(ids.IsDefaultOrEmpty||ids.Length>RiskTradeScope.MaxSelected||ids.Any(i=>i==Guid.Empty)||ids.Distinct().Count()!=ids.Length))
            throw Error("risk_trade_scope","Choose distinct trades, or explicitly select the whole book scope.");
        var time=RequestTime(request.Time,opening.Close is not null,opening.At,closing.At);
        BookScope.RequireSelection(request.BookIds,request.PortfolioIds);
        return (selection,time);
    }
    private static MarketDataException UnsupportedContext()=>
        Error("pnl_context","Select increasing closes, nondecreasing knowledge cutoffs and the explicit supported P&L policies.");
    internal async Task<object> Run(NpgsqlConnection connection,TradingView opening,TradingView closing,TradingPnlRequest request,CancellationToken ct)
    {
        var (selection,time)=Admit(request,opening.Frame,closing.Frame);
        PnlKnowledge.Require(PnlKnowledge.Resolve(request),opening.Context,closing.Context);
        if(SchedulePreview.ParseAt(opening.Context.KnownAt)>SchedulePreview.ParseAt(closing.Context.KnownAt))throw UnsupportedContext();
        // Endpoint pricing does not qualify custody's time, knowledge, reservation
        // or independent-cash bridge. Check both retained cuts before valuing
        // either endpoint, including agreements born inside the selected window.
        await RequireServiceContinuation(connection,opening,closing.Frame.At,request,ct);
        await RequireServiceContinuation(connection,closing,closing.Frame.At,request,ct);
        var timeDiagnostics=new List<object>();var timeValues=new List<ExactMoney>();var missingTime=false;
        var first=await Read(connection,opening,request,ct,request.VolatilityDynamics);
        // A recorded prior close's clock is read with its endpoint, and decided before the closing endpoint is prepared.
        time??=ConventionTime(first.Convention!,opening.Frame.At);
        var last=await Read(connection,closing,request,ct);
        if(request.TradeIds is {} selected&&!selected.ToHashSet().SetEquals(first.Trades.Concat(last.Trades).Select(t=>t.TradeId)))
            throw Error("risk_trade_scope","Every selected trade must be available in the named books at one or both endpoints.");
        var evidence=ImmutableArray.CreateBuilder<PnlGreekRun>();var movements=ImmutableArray.CreateBuilder<PnlFactorMovement>();
        var volMovements=ImmutableArray.CreateBuilder<PnlVolatilityMovement>();
        var openingPoints=ImmutableArray.CreateBuilder<PnlAccountingPoint>();
        if(first.Point is {} emptyOpening)openingPoints.Add(emptyOpening);
        var plans=new List<Samples>();
        var factorDetails=new List<object>();
        var volFactorDetails=new List<object>();
        var closingFactors=Canonical(last.Prepared?.Markets.SelectMany(m=>m.Data.Model.QuoteFactors(m.Snapshot))??[]).ToDictionary(f=>f.Input);
        // The opening holdings' price factors in reading order: one curve after the other, each by delivery period.
        var axes=first.Prepared is {} held?CurveRiskAxes.ByCurveAndDelivery(held,Canonical(held.Markets.SelectMany(m=>m.Connected.Factors)),ct):[];
        var priceLabels=await ReferenceDisplay.Read(connection,axes.Select(f=>f.Unit),ct);
        if(axes.Length>RiskEngine.MaxSensitivityAxes)
            throw Error("pnl_factor_limit",$"This scope has {axes.Length} price factors. The opening-Greeks explanation covers at most {RiskEngine.MaxSensitivityAxes}; choose a smaller scope.");
        var ordinals=axes.Select((f,n)=>(f.Input,Ordinal:n)).ToDictionary(a=>a.Input,a=>a.Ordinal);
        string Axis(QuoteFactor factor)=>"price_"+ordinals[factor.Input];
        var steps=PortfolioValuation.LargestPriceSteps((first.Prepared?.Markets??[]).SelectMany(m=>m.Connected.DeclaredPriceSteps));
        var bumps=new Dictionary<InputKey,ExactDecimal>();
        foreach(var factor in axes)
        {
            ExactDecimal? priceStep=steps.TryGetValue(factor.Input,out var declared)?declared:null;
            var label=CurveRiskAxes.Quote(first.Prepared!,factor,ct).Label;
            try{bumps[factor.Input]=selection.Bump.Size(factor.TradingTick,priceStep);}
            catch(MarketDataException e)when(e.Code=="pnl_factor_bump"){throw Error(e.Code,$"{label}: {e.Message}");}
            // A factor with no exact closing price keeps its opening estimates and has no movement to explain.
            var end=closingFactors.TryGetValue(factor.Input,out var quoted)&&quoted.Unit==factor.Unit&&quoted.Quote==factor.Quote?quoted:null;
            var change=end is null?(ExactDecimal?)null:end.BaseValue-factor.BaseValue;
            movements.Add(new(Axis(factor),factor.Unit,change));
            factorDetails.Add(new{axis=Axis(factor),label,input=factor.Input,unit=factor.Unit,unitLabel=priceLabels.Price(factor.Unit),priceTick=factor.TradingTick.ToString(),
                bump=new{size=bumps[factor.Input].ToString(),priceStep=priceStep?.ToString()},
                opening=new{price=factor.BaseValue.ToString(),observation=factor.Observation},
                closing=end is null?null:(object)new{price=end.BaseValue.ToString(),observation=end.Observation},
                change=change is null?null:(object)new{price=change.Value.ToString()},
                unavailableReason=end is null?TradingPnlAttribution.ClosingPriceUnavailable:null});
        }
        var volAxesByMarket=new Dictionary<DefinitionRevision,List<ConnectedSensitivityAxis>>();
        if(request.VolatilityDynamics is {} dynamics&&first.Prepared is {} openPrepared)
        {
            var openByInput=openPrepared.Options?.Bindings.Values.Where(b=>b.Calibration.AnchorVolatility is not null).ToDictionary(b=>b.Id)
                ??new Dictionary<Guid,FuturesOptionMarketBinding>();
            var closeByInstrument=last.Prepared?.Options?.Bindings??ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty;
            var pinsBySurface=openPrepared.VolSurfaceBindings.ToDictionary(p=>p.SurfaceRevisionId);
            var seenVolInputs=new HashSet<Guid>();
            var volEntries=new List<(PortfolioValuation.MarketPartition Market,VolatilityInput Input,FuturesOptionMarketBinding Binding,RetainedVolSurfaceBinding Pin)>();
            foreach(var market in openPrepared.Markets)
            {
                foreach(var volInput in market.Connected.UnitContracts.SelectMany(c=>c.Volatility).DistinctBy(v=>v.Id))
                {
                    if(!seenVolInputs.Add(volInput.Id))continue;
                    if(!openByInput.TryGetValue(volInput.Id,out var binding)||volInput.SurfaceId is not {} surfaceId||
                        !pinsBySurface.TryGetValue(surfaceId,out var pin))
                        throw Error("vol_dynamics_policy",VolSurfaceBindingStore.Refusal("vol_dynamics_policy"));
                    volEntries.Add((market,volInput,binding,pin));
                }
            }
            volEntries.Sort((a,b)=>
            {
                var c=string.CompareOrdinal(a.Binding.Instrument.Series.Key.Code,b.Binding.Instrument.Series.Key.Code);
                return c!=0?c:a.Input.Id.CompareTo(b.Input.Id);
            });
            if(axes.Length+volEntries.Count>RiskEngine.MaxSensitivityAxes)
                throw Error("pnl_factor_limit",$"This scope has {axes.Length} price factors and {volEntries.Count} option volatility factors. The opening-Greeks explanation covers at most {RiskEngine.MaxSensitivityAxes} combined axes; choose a smaller scope.");
            var two=ExactDecimal.Parse("2");var one=ExactDecimal.Parse("1");
            for(var i=0;i<volEntries.Count;i++)
            {
                var (market,volInput,binding,pin)=volEntries[i];
                if(!first.OpeningVolShocks.TryGetValue((pin.DefinitionId,pin.DefinitionVersion),out var shock))
                    throw Error("vol_surface_shock_default_required",VolSurfaceShockDefaultStore.Refusal("vol_surface_shock_default_required"));
                var step=ExactDecimal.Parse(shock.Default.Amount!);
                try{_=step.DivideExact(two);_=step*two;}
                catch(MarketDataException e){throw new MarketDataException("vol_surface_shock_default_required",$"The active default volatility shock for {pin.Product.Code} ({step}) is not half-divisible for central finite differences.",e);}
                var volAxisId="vol_"+i;
                SensitivityInput volSensitivity=shock.Default.Basis switch
                {
                    VolSurfaceShockDefault.Relative=>new RelativeVolatilitySensitivityInput(volInput.Id,step,RelativeVolatilitySensitivityInput.Convention),
                    VolSurfaceShockDefault.Absolute=>new VolatilitySensitivityInput([new VolatilityWeight(volInput.Id,one)],step,VolatilitySensitivityInput.Convention),
                    _=>throw Error("vol_surface_shock_default",$"Unsupported volatility shock default basis '{shock.Default.Basis}'.")
                };
                if(!volAxesByMarket.TryGetValue(market.Snapshot.Definitions,out var marketVolList))
                    volAxesByMarket[market.Snapshot.Definitions]=marketVolList=[];
                marketVolList.Add(new(volAxisId,volSensitivity,selection.Delta,selection.Gamma));
                closeByInstrument.TryGetValue(binding.Instrument.Id,out var closeBinding);
                var volMove=VolSurfaceTransport.VolatilityMovement(volAxisId,volInput,closeBinding?.Calibration.AnchorVolatility,closeBinding?.BaseFutures,dynamics);
                volMovements.Add(volMove);
                volFactorDetails.Add(new{
                    axis=volAxisId,
                    label=$"{binding.Instrument.Series.Key.Code} ({pin.Product.Code})",
                    seriesCode=binding.Instrument.Series.Key.Code,
                    productCode=pin.Product.Code,
                    inputId=volInput.Id,
                    surfaceRevisionId=pin.SurfaceRevisionId,
                    basis=shock.Default.Basis,
                    measure=VolSurfaceDynamics.VegaMeasure(dynamics),
                    dynamics,
                    bump=new{size=step.ToString(),basis=shock.Default.Basis,shockDefaultId=shock.Id,shockDefaultRevision=shock.Revision},
                    opening=new{volatility=volMove.OpeningVolatility,futures=binding.BaseFutures.ToString()},
                    closing=volMove.ClosingVolatility is null?null:(object)new{volatility=volMove.ClosingVolatility,futures=closeBinding?.BaseFutures.ToString()},
                    smileSlide=volMove.SmileSlide,
                    change=volMove.EffectiveChange is null?null:(object)new{volatility=volMove.EffectiveChange},
                    unavailableReason=volMove.UnavailableReason});
            }
        }
        foreach(var market in first.Prepared?.Markets??[])
        {
            ct.ThrowIfCancellationRequested();
            var priceAxes=market.Connected.Factors.OrderBy(factor=>ordinals[factor.Input]).Select(factor=>(
                Axis:new ConnectedSensitivityAxis(Axis(factor),new PriceSensitivityInput(new(CurveShockCoordinate.MarketQuote,new ContractCurveTarget(factor.Curves[0],factor.Contract),
                    factor.Unit,bumps[factor.Input],ConnectedRiskBump.Convention)),selection.Delta,selection.Gamma),factor.Input)).ToArray();
            var marketVolAxes=volAxesByMarket.GetValueOrDefault(market.Snapshot.Definitions)??[];
            ConnectedRiskScenario? timeSample=null;
            var clock=time.Target;
            try
            {
                _=RiskEngine.WithClock(market.Connected,clock,ct);
                timeSample=new("time_effect","Frozen-input time effect",[]){Clock=clock};
            }
            catch(MarketDataException e)when(e.Code is "valuation_time_unsupported" or "valuation_time_coverage" or "discount_roll_unsupported" or "discount_coverage" or "valuation_time_event")
            {missingTime=true;timeDiagnostics.Add(new{snapshotId=market.Snapshot.Id,status="unavailable",code=e.Code,detail=e.Message,clock,request.Time.Mode});}
            if(priceAxes.Length==0&&marketVolAxes.Count==0&&timeSample is null){plans.Add(new(market,null));continue;}
            var mixed=TradingPnlAttribution.JointPairs(market.Connected,[..priceAxes.Select(a=>(a.Axis.Id,a.Input))],selection.Gamma);
            if(mixed.Length>RiskEngine.MaxMixedSensitivities)
                throw Error("pnl_factor_limit",$"Holdings in this scope price {mixed.Length} pairs of factors together. The mixed-gamma explanation covers at most {RiskEngine.MaxMixedSensitivities}; choose a smaller scope.");
            plans.Add(new(market,new(ConnectedFiniteDifferenceRequest.HalfNominalDouble,[..priceAxes.Select(a=>a.Axis),..marketVolAxes],mixed){AdditionalScenarios=timeSample is null?[]:[timeSample]}));
        }
        var workload=new List<RiskValuationWork>();
        if(first.Prepared is {} initial)workload.Add(RiskValuationAdmission.Work(initial,[..plans.Select(p=>1+(p.Request?.SampleCount??0))],RiskDetail.Holdings));
        if(last.Prepared is {} final)workload.Add(RiskValuationAdmission.Work(final,[..final.Markets.Select(_=>1)],RiskDetail.Holdings));
        RiskValuationAdmission.Require(workload,axes.Length+volMovements.Count);
        var closingPoint=(last.Point??PnlAccountingPoint.Combine([..last.Prepared!.Markets.Select(m=>RiskEngine.CaptureAccounting(m.Connected,ct))])).WithLedger(last.Cash);
        foreach(var plan in plans)
        {
            var market=plan.Market;
            if(plan.Request is null){openingPoints.Add(RiskEngine.CaptureAccounting(market.Connected,ct));continue;}
            var run=RiskEngine.CalculateFiniteDifferences(market.Connected,plan.Request,
                RiskEngine.ExactNumericalPolicy,ct,RiskDetail.Holdings);
            if(plan.Request.AdditionalScenarios.SingleOrDefault() is {} timeSample)
            {
                var timeResult=run.Repricing.Scenarios.Single(s=>s.Id==timeSample.Id);
                timeValues.AddRange(timeResult.Groups.SelectMany(g=>g.Totals).Select(t=>t.Values.Pnl));
                timeDiagnostics.Add(new{snapshotId=market.Snapshot.Id,status="complete",request.Time.Mode,clock=timeSample.Clock,
                    scenario=timeResult.Scenario,groups=timeResult.Groups});
            }
            var captured=PnlGreekRun.Capture(market.Connected,run);evidence.Add(captured);
            openingPoints.Add(RiskEngine.CaptureAccounting(market.Connected,captured,ct));
        }
        var openingPoint=PnlAccountingPoint.Combine(openingPoints.ToImmutable()).WithLedger(first.Cash);
        RequireScope(first,openingPoint);RequireScope(last,closingPoint);
        if(openingPoint.Positions.IsEmpty&&closingPoint.Positions.IsEmpty&&openingPoint.Flows.IsEmpty&&closingPoint.Flows.IsEmpty&&
            first.Commissions.Facts.IsEmpty&&last.Commissions.Facts.IsEmpty&&first.Commissions.Assessments.IsEmpty&&last.Commissions.Assessments.IsEmpty)
            throw Error("pnl_position","This scope has no holdings, accounting cash or commission facts at the endpoints.");
        var accounting=TradingPnlAccounting.Compare(openingPoint,closingPoint,request.AccountingPolicy);
        var commissions=CommissionPnl.Compare(first.Commissions,last.Commissions,CommissionPnl.Policy);
        FxReportingPrepared? fx=null;object? reportingCurrency=null;
        if(request.Fx is {} conversion)
        {
            fx=await new FxReportingStore(database).Prepare(connection,conversion,
                FxReportingStore.Queries(openingPoint).Concat(FxReportingStore.Queries(closingPoint))
                    .Concat(FxCommissionPnl.Queries(first.Commissions,last.Commissions)),ct);
            reportingCurrency=FxReportingStore.Wire(FxReportingPnl.Compare(FxReportingStore.Point(openingPoint),FxReportingStore.Point(closingPoint),fx.Market),
                fx.Diagnostics,FxCommissionPnl.Compare(commissions,fx.Market));
        }
        var report=TradingPnlAttribution.Explain(accounting,evidence.ToImmutable(),movements.ToImmutable(),volMovements.ToImmutable(),request.AttributionPolicy);
        var identities=(first.Prepared?.Positions??[]).Concat(last.Prepared?.Positions??[]).GroupBy(p=>(p.TradeId,p.BindingId)).ToDictionary(g=>g.Key,g=>g.Last());
        // Holdings read by trade reference, then instrument reference. Ledger cash of a trade held at neither close has no reference and comes last.
        var listed=report.Positions.Select(p=>(Row:p,Held:identities.GetValueOrDefault((p.Accounting.Position.TradeId,p.Accounting.Position.BindingId))))
            .OrderBy(p=>p.Held is null).ThenBy(p=>p.Held?.TradeReference,StringComparer.Ordinal).ThenBy(p=>p.Held?.InstrumentReference,StringComparer.Ordinal).ToArray();
        var greeks=GreekLabels(request.VolatilityDynamics);
        // The policies a report ran under, with the agreement of its deltas and of its gammas.
        var policies=new{accounting=request.AccountingPolicy,attribution=request.AttributionPolicy,volatilityDynamics=request.VolatilityDynamics,
            factors=request.FactorPolicy,timeModes=TimeModes,clockPolicy=ClockChange.FrozenInputs,
            clocks=Clocks(),maxAxes=RiskEngine.MaxSensitivityAxes,absoluteTolerance=selection.Delta.Absolute.ToString(),deltaRelativeTolerance=selection.Delta.Relative.ToString(),
            gammaRelativeTolerance=selection.Gamma.Relative.ToString(),coverage=Coverage(selection,request.VolatilityDynamics)};
        var currencyLabels=await ReferenceDisplay.Read(connection,[],ct,report.Positions.Select(p=>p.Accounting.Currency));
        var result=new{id=Guid.NewGuid(),version="trading_pnl_report_v2",engineVersion=RiskJobs.EngineVersion,valuationPolicy=Pricing(request),
            volatilityDynamics=request.VolatilityDynamics,
            deltaMeasure=request.VolatilityDynamics is null?null:VolSurfaceDynamics.DeltaMeasure(request.VolatilityDynamics),
            gammaMeasure=request.VolatilityDynamics is null?null:VolSurfaceDynamics.GammaMeasure(request.VolatilityDynamics),
            mixedGammaMeasure=request.VolatilityDynamics is null?null:VolSurfaceDynamics.MixedGammaMeasure(request.VolatilityDynamics),
            vegaMeasure=request.VolatilityDynamics is null?null:VolSurfaceDynamics.VegaMeasure(request.VolatilityDynamics),
            request,scope=new{books=first.BookDescriptions.Concat(last.BookDescriptions).DistinctBy(b=>b.Id("id")).ToArray(),tradeSelection=request.TradeIds is null?"All trades in the selected books":"Selected trades"},
            policies,reportingCurrency,commissions=CommissionPnlStore.Wire(commissions),opening=new{opening.Frame.Id,opening.Frame.Name,opening.Frame.At,opening.Context,close=Close(first)},
            closing=new{closing.Frame.Id,closing.Frame.Name,closing.Frame.At,closing.Context,close=Close(last)},
            time=new{request.Time.Mode,status=missingTime?"unavailable":"complete",clock=time.Clock,
                totals=missingTime?null:timeValues.GroupBy(v=>v.Currency).Select(g=>new{currency=g.Key,value=Money(g.Aggregate((a,b)=>a.Add(b)))}).ToArray(),partitions=timeDiagnostics},
            factors=factorDetails,
            volatilityFactors=volFactorDetails,
            totals=report.Positions.GroupBy(p=>p.Accounting.Currency).Select(g=>
            {
                var rows=g.ToArray();
                return new{currency=g.Key,currencyLabel=currencyLabels.Currency(g.Key),values=Values(rows),bridge=Bridge(rows,request.VolatilityDynamics),
                    // What each factor these holdings price explains by itself.
                    factorEffects=movements.Select(m=>m.Axis).Where(axis=>rows.Any(r=>r.Contributions.Any(c=>c.Axes.Contains(axis)))).Select(axis=>new{axis,
                        delta=Greek(TradingPnlAttribution.Effect(rows,RiskEngine.CentralDelta,axis)),gamma=Greek(TradingPnlAttribution.Effect(rows,RiskEngine.CentralGamma,axis))}),
                    volatilityFactorEffects=volMovements.Select(m=>m.Axis).Where(axis=>rows.Any(r=>r.Contributions.Any(c=>c.Axes.Contains(axis)))).Select(axis=>new{axis,
                        vega=Greek(TradingPnlAttribution.Effect(rows,RiskEngine.CentralVega,axis))}),
                    greekCoverage=rows.SelectMany(r=>r.Contributions).Any(c=>c.Amount is null)?"partial":
                        request.VolatilityDynamics is null?"selected_price_factors":"selected_price_and_volatility_factors"};
            }).ToArray(),
            positions=listed.Select(p=>new{position=p.Row.Accounting.Position,tradeReference=p.Held?.TradeReference,instrumentReference=p.Held?.InstrumentReference,
                p.Row.Accounting.OpeningMissingAssessments,p.Row.Accounting.ClosingMissingAssessments,
                state=p.Row.Accounting.HeldAtOpening?p.Row.Accounting.HeldAtClosing?"continuing":"closed":p.Row.Accounting.HeldAtClosing?"new":"cash_only",values=Values([p.Row]),
                contributions=p.Row.Contributions.Select(c=>new{c.Formula,c.Measure,label=greeks.Single(g=>g.Formula==c.Formula).Label,c.Axes,c.Units,c.FactorUnits,c.Estimate,
                    amount=c.Amount is null?null:Money(c.Amount),c.UnavailableReason})}).ToArray(),
            holdings=new{opening=first.Prepared?.Positions??[],closing=last.Prepared?.Positions??[]},
            discounts=new{opening=DiscountEvidence(first.Prepared?.DiscountInputs??[]),closing=DiscountEvidence(last.Prepared?.DiscountInputs??[])},
            sensitivities=evidence.Select(e=>new{e.Context,e.GraphManifestId,e.Risk.Repricing.NumericalPolicy,e.Risk.Request.Convention,
                axes=e.Risk.Request.Axes.Select(a=>new{a.Id,a.Bump.Size,a.Bump.Unit,a.DeltaTolerance,a.GammaTolerance}),e.Risk.Request.Mixed,
                e.Risk.Repricing.BaseScenario,samples=e.Risk.Repricing.Scenarios.Select(s=>new{s.Id,s.Scenario,s.GraphWork}),
                e.Risk.Repricing.Work,e.Risk.Repricing.GraphWork}).ToArray(),
            sources=(first.Prepared?.Markets??[]).Concat(last.Prepared?.Markets??[]).Select(m=>new{m.Data.DefinitionRevision,m.Data.ReferenceRevision,m.Frame.Id,m.Frame.ContextId,m.Frame.At,
                scenarioId=m.Connected.Scenario.Id,manifestId=m.Connected.Scenario.Plan.ManifestId,contracts=m.Connected.UnitContracts}).ToArray()};
        var receipts=new[]{first,last}.Select(e=>new PnlEndpointReceipt(JsonSerializer.SerializeToElement(RetainedFrames.Record(e.View.CalculationFrame),RiskJobs.Json),ReadInputCoordinates.From(e.View.Context),e.Books,
            [..e.Trades.Select(t=>t.TradeId)],e.Prepared?.Markets.Select(m=>new PnlSourceReceipt(CatalogueSource.From(m.Data),
                JsonSerializer.SerializeToElement(RetainedFrames.Record(m.Frame),RiskJobs.Json))).ToImmutableArray()??[],[..e.Cash.Select(PnlCashReceipt.From)],e.CashTradeSelection)
                {Commissions=CommissionPnlStore.Receipt(e.Commissions),
                 VolSurfaceBindings=e.Prepared is {VolSurfaceBindings.IsEmpty:false} prepared?prepared.VolSurfaceBindings:null}).ToImmutableArray();
        await Reauthorize(connection,receipts,ct);
        var fxReceipts=fx?.Receipts??[];
        await new FxReportingStore(database).Reauthorize(connection,fxReceipts,ct);
        return new PnlCalculated(JsonSerializer.SerializeToElement(result,RiskJobs.Json),receipts){FxSources=fxReceipts};
    }

    private async Task RequireServiceContinuation(NpgsqlConnection connection,TradingView view,DateTimeOffset through,TradingPnlRequest request,CancellationToken ct)
    {
        await using(var save=ScheduleStore.Command(connection,"SAVEPOINT pnl_custody_fence"))await save.ExecuteNonQueryAsync(ct);
        try
        {
            await view.Bind(connection,database.Manifest.CatalogId,ct);
            await TradingContext.Bind(connection,database.Manifest.CatalogId,view.CalculationFrame,view.Context,ct);
            var books=BookScope.Select(await BookScope.Read(connection,database.Manifest.CatalogId,ct),request.BookIds,request.PortfolioIds)
                .Select(b=>b.Id("id")).Order().ToArray();
            if(books.Length==0)return;
            await using(var transport=ScheduleStore.Command(connection,
                "SELECT security.gas_transport_financial_projection_fence($1,$2,$3,$4,$5::uuid[],$6::uuid[])",database.Manifest.CatalogId,
                view.Context.ContextId!.Value,view.Frame.At,through,books,(object?)request.TradeIds?.ToArray()??DBNull.Value))
                if(Equals(await transport.ExecuteScalarAsync(ct),true))
                    throw Error("gas_transport_financial_pnl","Cross-clock Transport P&L requires qualified market-value, expiry and independent cash continuation. Current-clock valuation and price stress remain available.");
            await using var fence=ScheduleStore.Command(connection,
                "SELECT security.gas_park_custody_projection_fence($1,$2,$3,$4,$5::uuid[],$6::uuid[])",database.Manifest.CatalogId,
                view.Context.ContextId!.Value,view.Frame.At,through,books,request.TradeIds?.ToArray()??Array.Empty<Guid>());
            if(Equals(await fence.ExecuteScalarAsync(ct),true))
                throw Error("gas_custody_pnl","Cross-clock custody P&L requires a separately qualified continuation for custody, title-preserving reservations and independent cash. Current-clock valuation and market stress remain available.");
        }
        finally
        {
            await using var rollback=ScheduleStore.Command(connection,"ROLLBACK TO SAVEPOINT pnl_custody_fence; RELEASE SAVEPOINT pnl_custody_fence");
            await rollback.ExecuteNonQueryAsync(ct);
        }
    }

    // A report selects no gas valuation policy, so books that hold independently owned gas are reported only by trade.
    private async Task<Endpoint> Read(NpgsqlConnection connection,TradingView view,TradingPnlRequest request,CancellationToken ct,string? volatilityDynamics=null)
    {
        try{return await ReadView(connection,view,request,ct,volatilityDynamics);}
        catch(MarketDataException e)when(e.Code=="gas_owned_policy_required")
        {
            throw new MarketDataException(e.Code,"These books hold independently owned gas, which a P&L report does not value. Name the trades to report instead.",e);
        }
    }
    // Each date is read in a view of its own. A whole-book date admits its exact source there, and the request's one
    // source slot is free again for the other date once that source has been required.
    private Task<Endpoint> ReadView(NpgsqlConnection connection,TradingView view,TradingPnlRequest request,CancellationToken ct,string? volatilityDynamics=null)=>
        database.TemporaryView(connection,"pnl_endpoint",async()=>
        {
            await view.Bind(connection,database.Manifest.CatalogId,ct);
            await TradingContext.Bind(connection,database.Manifest.CatalogId,view.CalculationFrame,view.Context,ct);
            var books=await BookScope.Read(connection,database.Manifest.CatalogId,ct);
            var selectedBooks=BookScope.Select(books,request.BookIds,request.PortfolioIds);
            var chosen=selectedBooks.Select(b=>b.Id("id")).Order().ToImmutableArray();
            if(chosen.IsEmpty)throw Error("pnl_position","Select readable books before running P&L.");
            var available=await RiskTradeScope.Read(connection,database.Manifest.CatalogId,chosen,ct,request.TradeIds);
            if(!available.AllAvailable)throw new PreviewDeniedException();
            var convention=view.Frame.Close is {} close?await CloseConventions.Read(connection,database.Manifest.CatalogId,close,ct):null;
            var frame=view.CalculationFrame;var data=await MarketInputSelection.Root(database,connection,frame,ct,referenceScope:ReferenceReadScope.TradeValuation);
            PortfolioValuation.Prepared? prepared=null;
            PnlAccountingPoint? point=null;
            var openingVolShocks=ImmutableDictionary<(Guid DefinitionId,int Version),VolSurfaceShockDefaultRevision>.Empty;
            if(available.Trades.IsEmpty)
            {
                // An empty point attests complete coverage of its books. A whole-book date proves that they hold no
                // independently owned gas here, as preparation proves it for a date that holds trades.
                if(request.TradeIds is null)await GasOwnedPortfolio.RequireScope(connection,database,frame,chosen,configured:false,ct);
                point=new(view.Context.ContextId!.Value,frame.Id,frame.At,SchedulePreview.ParseAt(view.Context.KnownAt),[],[],PnlAccountingCoverage.Complete);
            }
            else
            {
                prepared=await new PortfolioValuation(database).Prepare(connection,data,frame,data.Snapshot(frame),view.Context,chosen,
                    Pricing(request),[],[],ct,selection:request.TradeIds is null?null:new RiskTradeSelection(available.Trades),accounting:true,volatilityDynamics:volatilityDynamics);
                if(!prepared.Excluded.IsEmpty)throw Error("pnl_incomplete_valuation","A full P&L report cannot omit unvalued holdings. Resolve their valuation before running this scope.");
                if(volatilityDynamics is not null&&!prepared.VolSurfaceBindings.IsEmpty)
                {
                    var catalog=database.Manifest.CatalogId;
                    var owners=prepared.VolSurfaceBindings.Select(b=>new VolSurfaceShockOwner(catalog,b.DefinitionId,b.DefinitionVersion)).Distinct().ToImmutableArray();
                    var states=await VolSurfaceShockDefaultStore.ReadActive(connection,catalog,view.Context.ContextId!.Value,frame.At,owners,ct);
                    openingVolShocks=states.Where(s=>s.Selected is not null).ToImmutableDictionary(s=>(s.Owner.DefinitionId,s.Owner.Version),s=>s.Selected!);
                }
            }
            await RequireBound(connection,view,ct);
            var cash=await CashLedger(connection,view.CalculationFrame,SchedulePreview.ParseAt(view.Context.KnownAt),chosen,request.TradeIds,ct);
            var commissions=await CommissionPnlStore.Read(connection,database.Manifest.CatalogId,view.CalculationFrame,SchedulePreview.ParseAt(view.Context.KnownAt),chosen,request.TradeIds,cash,ct);
            return new Endpoint(view,convention,point,prepared,available.Trades,chosen,selectedBooks,cash,request.TradeIds,commissions){OpeningVolShocks=openingVolShocks};
        },ct);
    // An exact amount as the shared amount display reads it; the page asks the backend for its display text.
    private static object Money(ExactMoney m)=>new{amount=m.ToExactString(),currency=m.Currency};
    private static object Greek(PnlGreekEffect effect)=>new{amount=effect.Amount is null?null:Money(effect.Amount),unavailableEstimates=effect.Unavailable};
    private static ExactMoney Sum(PnlAttributionPosition[] rows,Func<PnlAttributionPosition,ExactMoney> read)=>rows.Select(read).Aggregate((a,b)=>a.Add(b));
    // The reconciled amounts of one currency's holdings, or of one holding. What opening Greeks explain has no amount
    // when none of the estimates is available; the residual is the value movement less the available ones either way.
    private static object Values(PnlAttributionPosition[] rows)
    {
        var explained=TradingPnlAttribution.Explained(rows);
        return new{openingUnassessedDays=rows.Sum(r=>r.Accounting.OpeningUnassessedDays),closingUnassessedDays=rows.Sum(r=>r.Accounting.ClosingUnassessedDays),incomplete=rows.Any(r=>r.Accounting.Incomplete),openingValue=Money(Sum(rows,r=>r.Accounting.OpeningValue)),closingValue=Money(Sum(rows,r=>r.Accounting.ClosingValue)),
            valueMovement=Money(Sum(rows,r=>r.Accounting.ValueMovement)),cash=Money(Sum(rows,r=>r.Accounting.PeriodCash)),priorCash=Money(Sum(rows,r=>r.Accounting.PriorCashKnowledgeAdjustment)),
            transfers=Money(Sum(rows,r=>r.Accounting.NonEarningTransfers)),economicPnl=Money(Sum(rows,r=>r.Accounting.EconomicPnl)),
            // Commission payments, stated apart and never part of economic P&L (D496).
            commissions=Money(Sum(rows,r=>r.Accounting.CommissionPayments)),
            explained=explained.Amount is null?null:Money(explained.Amount),residual=Money(Sum(rows,r=>r.ResidualValueMovement)),unavailableEstimates=explained.Unavailable};
    }
    // The steps from zero to one currency's economic P&L, each of a kind: an opening Greek, the residual, period cash
    // or an adjustment. A Greek effect with no available estimate has no amount and moves nothing here: whatever it
    // would explain stays in the residual.
    private static object Bridge(PnlAttributionPosition[] rows,string? volatilityDynamics=null)
    {
        var greeks=GreekLabels(volatilityDynamics);
        (string Label,string Kind,ExactMoney? Amount,int Unavailable)[] steps=[..greeks.Select(g=>
            {var effect=TradingPnlAttribution.Effect(rows,g.Formula);return(g.Label,"greek",effect.Amount,effect.Unavailable);}),
            ("Residual","residual",Sum(rows,r=>r.ResidualValueMovement),0),("Cash","cash",Sum(rows,r=>r.Accounting.PeriodCash),0),
            ("Prior cash corrections","adjustment",Sum(rows,r=>r.Accounting.PriorCashKnowledgeAdjustment),0),
            ("Transfers","adjustment",Sum(rows,r=>r.Accounting.NonEarningTransfers).Scale(ExactDecimal.Parse("-1")),0)];
        var cumulative=ExactMoney.Parse("0",rows[0].Accounting.Currency);
        return steps.Select(step=>
        {
            var start=cumulative;if(step.Amount is not null)cumulative=cumulative.Add(step.Amount);
            return new{label=step.Label,kind=step.Kind,amount=step.Amount is null?null:Money(step.Amount),start=Money(start),end=Money(cumulative),unavailableEstimates=step.Unavailable};
        }).ToArray();
    }
    internal static object DiscountEvidence(ImmutableArray<PortfolioDiscountEvidence> payments)=>DiscountEvidenceProjection.Create(payments,"pnl_discount_evidence");
    private static void RequireScope(Endpoint endpoint,PnlAccountingPoint point)
    {
        var trades=endpoint.Trades.Select(t=>t.TradeId).ToHashSet();
        if(point.Positions.Any(p=>!endpoint.Books.Contains(p.Position.BookId)||!trades.Contains(p.Position.TradeId))||
            point.Flows.Any(f=>!endpoint.Books.Contains(f.Position.BookId)||!trades.Contains(f.Position.TradeId)&&!endpoint.Cash.Contains(f)))
            throw Error("pnl_accounting_coverage","Every value and ledger-only cash contribution must belong to the exact authorized native scope.");
    }
    private static QuoteFactor[] Canonical(IEnumerable<QuoteFactor> factors)
    {
        var groups=factors.GroupBy(f=>f.Input).ToArray();
        foreach(var group in groups)
        {
            var first=group.First();
            if(group.Any(f=>f.Unit!=first.Unit||f.Quote!=first.Quote||f.BaseValue!=first.BaseValue||f.TradingTick!=first.TradingTick||f.Contract!=first.Contract||f.Observation!=first.Observation))
                throw Error("pnl_factor_conflict","Every primitive input shared by market partitions requires identical exact price, unit, observation and bump terms.");
        }
        return groups.Select(g=>g.First()).ToArray();
    }
    internal async Task Reauthorize(NpgsqlConnection connection,ImmutableArray<PnlEndpointReceipt> receipts,CancellationToken ct)
    {
        foreach(var receipt in receipts)
        {
            var frame=RetainedFrames.Read(System.Text.Json.Nodes.JsonNode.Parse(receipt.Frame.GetRawText())!);
            var inputContext=await receipt.Inputs.Resolve(connection,database.Manifest.CatalogId,ct);
            var view=TradingView.Retained(frame,inputContext);
            await using(var save=ScheduleStore.Command(connection,"SAVEPOINT pnl_receipt"))await save.ExecuteNonQueryAsync(ct);
            try
            {
                await view.Bind(connection,database.Manifest.CatalogId,ct);
                await TradingContext.Bind(connection,database.Manifest.CatalogId,view.CalculationFrame,view.Context,ct);
                var books=await BookScope.Read(connection,database.Manifest.CatalogId,ct);BookScope.Validate(books,receipt.Books,[]);
                var trades=await RiskTradeScope.Read(connection,database.Manifest.CatalogId,receipt.Books,ct,receipt.CashTradeSelection);
                if(!trades.AllAvailable||!trades.Trades.Select(t=>t.TradeId).ToHashSet().SetEquals(receipt.Trades))throw new PreviewDeniedException();
                _=await MarketInputSelection.Root(database,connection,frame,ct,referenceScope:ReferenceReadScope.TradeValuation);
                var sourceFrames=new Dictionary<Guid,InputFrame>();
                foreach(var source in receipt.Sources)
                {
                    var inputs=RetainedFrames.Read(System.Text.Json.Nodes.JsonNode.Parse(source.Frame.GetRawText())!);
                    sourceFrames[source.Source.DefinitionRevisionId]=inputs;
                    _=await database.Read(connection,ct,ppaBundle:source.Source,observationIds:inputs.ObservationIds,referenceScope:ReferenceReadScope.TradeValuation);
                }
                if(receipt.VolSurfaceBindings is {IsDefaultOrEmpty:false} pinnedSurfaces)
                {
                    var catalog=database.Manifest.CatalogId;
                    var contextId=view.Context.ContextId!.Value;
                    var activeBindings=await VolSurfaceBindingStore.ReadActive(connection,catalog,contextId,frame.At,[..pinnedSurfaces.Select(b=>b.Product).Distinct()],ct);
                    var byProduct=activeBindings.Where(s=>s.Status=="bound"&&s.Selected is not null).ToDictionary(s=>s.Product,s=>s.Selected!);
                    var businessDate=PublishedSchedules.ContextDate(view.Context);
                    foreach(var pin in pinnedSurfaces)
                    {
                        if(!byProduct.TryGetValue(pin.Product,out var bound)||bound.Id!=pin.BindingId||bound.Revision!=pin.BindingRevision||
                            bound.Definition.Id!=pin.DefinitionId||bound.Definition.Version!=pin.DefinitionVersion||
                            bound.Definition.Model!=pin.Model||bound.Definition.SolverPolicy!=pin.SolverPolicy)
                            throw Error("vol_surface_binding_source","The retained volatility surface binding is unavailable in this context.");
                        if(!sourceFrames.TryGetValue(pin.DefinitionRevisionId,out var sourceFrame))
                            throw Error("vol_surface_binding_source","The retained volatility surface market source is unavailable in this context.");
                        await using var readSurface=ScheduleStore.Command(connection,
                            "SELECT security.read_bound_vol_surface($1,$2,$3::jsonb,$4,$5::uuid,$6,$7,$8::uuid,$9::integer)::text",
                            catalog,pin.DefinitionRevisionId,JsonSerializer.Serialize(pin.Product,VolSurfaceBindingStore.Json),businessDate,
                            (object?)sourceFrame.OriginCloseId??DBNull.Value,sourceFrame.At,sourceFrame.ObservationIds.ToArray(),
                            pin.DefinitionId,pin.DefinitionVersion);
                        var rawSurface=await readSurface.ExecuteScalarAsync(ct) as string;
                        if(rawSurface is null)
                            throw Error("vol_surface_stale","The retained volatility surface revision is no longer available in this context.");
                        var surfaceNode=System.Text.Json.Nodes.JsonNode.Parse(rawSurface)!.AsObject();
                        if(surfaceNode["revision"]!.GetValue<Guid>()!=pin.SurfaceRevisionId||
                            surfaceNode["inputsRevised"]!.GetValue<bool>()||
                            !surfaceNode["pinsMatch"]!.GetValue<bool>()||
                            surfaceNode["model"]!.GetValue<string>()!=pin.Model||
                            surfaceNode["solverPolicy"]!.GetValue<string>()!=pin.SolverPolicy)
                            throw Error("vol_surface_stale","The retained volatility surface revision is no longer available in this context.");
                    }
                }
                var cash=await CashLedger(connection,frame,SchedulePreview.ParseAt(view.Context.KnownAt),receipt.Books,receipt.CashTradeSelection,ct);
                if(!cash.Select(PnlCashReceipt.From).SequenceEqual(receipt.Cash))throw Error("pnl_accounting_coverage","The exact retained cash-allocation evidence is unavailable.");
                if(receipt.Commissions is {} retainedFees)
                {
                    var fees=await CommissionPnlStore.Read(connection,database.Manifest.CatalogId,frame,SchedulePreview.ParseAt(view.Context.KnownAt),receipt.Books,receipt.CashTradeSelection,cash,ct);
                    if(!JsonElement.DeepEquals(retainedFees,CommissionPnlStore.Receipt(fees)))
                        throw Error("commission_pnl_evidence","The exact retained fee facts and assessments are unavailable.");
                }
                await RequireBound(connection,view,ct);
            }
            finally{await using var rollback=ScheduleStore.Command(connection,"ROLLBACK TO SAVEPOINT pnl_receipt; RELEASE SAVEPOINT pnl_receipt");await rollback.ExecuteNonQueryAsync(ct);}
        }
    }
    private async Task<ImmutableArray<AccountingFlow>> CashLedger(NpgsqlConnection connection,InputFrame frame,DateTimeOffset knownAt,
        ImmutableArray<Guid> books,ImmutableArray<Guid>? trades,CancellationToken ct)
    {
        var native=await CashPaymentStore.Ledger(connection,database.Manifest.CatalogId,frame,books,trades,ct);
        var swaps=await SwapPnlStore.Ledger(connection,database.Manifest.CatalogId,frame,knownAt,books,trades,ct);
        return [..native.Concat(swaps).OrderBy(f=>f.AllocationId)];
    }
    private async Task RequireBound(NpgsqlConnection connection,TradingView view,CancellationToken ct)
    {
        await using var guard=ScheduleStore.Command(connection,"SELECT security.require_bound_market_context($1,$2,$3)",database.Manifest.CatalogId,view.Context.ContextId!.Value,view.Frame.At);
        await guard.ExecuteNonQueryAsync(ct);
    }
    private static MarketDataException Error(string code,string message)=>new(code,message);
}
