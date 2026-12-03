using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

// An American futures option under a nonflat rate curve, rolled from its source
// clock to a horizon about half-way to expiry.
public sealed class OptionClockResolutionTests
{
    private static readonly DateTimeOffset at = new(2031, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset horizon = at.AddDays(182);
    private static readonly DateTimeOffset expiry = at.AddDays(365);

    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision reference = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly FuturesOptionInstrument option;
    private readonly QuoteSpecification futureQuote;
    private readonly CurveModel model;
    private readonly MarketSnapshot source;
    private readonly SidePaymentKey payment;
    private readonly CurrencyDefaultDiscounting provider;
    private readonly SidePaymentFactor rolledFactor;
    private readonly OptionNumericalPolicy numerical;
    private readonly (CurveRequest Underlying, CurveRequest Settlement) requests;
    private readonly CurveBuild built;
    private readonly FuturesOptionMarketBinding binding;
    private readonly SolvedVolatility solved;
    private readonly FuturesOptionCalibrationReceipt receipt;
    private readonly Trade trade;
    private readonly ValuationSetup setup;
    private readonly ImmutableDictionary<CurveRequest, CurvePointKey> bindings;
    private readonly PreparedConnectedPortfolioRisk prepared;
    private readonly ExactDecimal pv;
    private readonly LifecycleCurrencyDiscounting lifecycle;
    private readonly FuturesOptionMarketBinding lifecycleBinding;
    private readonly ValuationPortfolio lifecyclePortfolio;
    private readonly AccountingPositionKey owner;
    private readonly LifecycleProjectionPolicy policy;
    private readonly LifecycleProjectionHorizon end;

    public OptionClockResolutionTests()
    {
        var futureKey=new ContractKey(revision,Guid.NewGuid());var optionKey=new ContractKey(revision,Guid.NewGuid());
        var futureSeries=new FuturesSeriesSpecification(R("future"),R("quantity"),R("usd"),D("1"),D("0.001"),R("location"),R("shape"),
            new(2032,2,1),new(2032,3,1),expiry.AddDays(5),R("quantity"),D("100"),LotBasis.FixedTotal,at.AddDays(-1),"physical");
        option=new FuturesOptionInstrument(new(R("option"),R("option_product"),R("future"),
            new(OptionRight.Call,D("3"),expiry,"american","exercise_into_future"),D("100"),R("usd"),R("option_lot"),D("0.001"),
            "synthetic_automatic_rule",false,null,FuturesOptionInstrument.PremiumPaidUpFront));
        QuoteSpecification Quote(string code)=>new(R(code),QuoteKind.Outright,R("usd"),R("quantity"),D("1"),D("0.001"),D("0.001"),D("0"),D("100"));
        futureQuote=Quote("future_quote");var optionQuote=Quote("option_quote");
        var underlyingSeries=new SeriesKey(revision,Guid.NewGuid());var settlementSeries=new SeriesKey(revision,Guid.NewGuid());
        var rateSeries=new[]{new SeriesKey(revision,Guid.NewGuid()),new SeriesKey(revision,Guid.NewGuid())};
        Curve Direct(string code,QuoteSpecification quote,ContractKey key)=>new(C(code),quote.Key,R("location"),R("shape"),new(SettlementKind.FutureSeries,null,null),
            CurveRule.Direct,[key],[],ObservationRole.DailySettlement,R("source"),null);
        model=new CurveModel(revision,reference,
            [new(R("quantity"),R("asset"),R("basis"),R("unit"),R("energy")),new(R("option_lot"),R("asset"),R("contracts"),R("contract"),R("count"))],
            [futureQuote,optionQuote],[new(futureKey,ContractKind.Future,new(2032,2,1),new(2032,3,1),futureSeries.LastTradingAt,futureSeries.Key),
                new(optionKey,ContractKind.FutureOption,new(2032,2,1),new(2032,3,1),expiry,option.SeriesKey)],
            [Direct("future",futureQuote,futureKey),Direct("option",optionQuote,optionKey)],[futureSeries],
            [new(R("rate"),NumericKind.Dimensionless,null,null,D("-0.5"),D("1"))],
            [new(underlyingSeries,futureKey,futureQuote.Key,null),new(settlementSeries,optionKey,optionQuote.Key,null),..rateSeries.Select(s=>new MarketSeries(s,null,null,R("rate")))]);
        SelectedObservation Select(SeriesKey series,string value,ObservationRole role)=>new(new(series,InputUse.Variable),
            new(new(revision.CatalogId,Guid.NewGuid()),series,R("source"),role,PublicationState.Final,at,D(value)));
        source=new MarketSnapshot(Guid.NewGuid(),revision,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [Select(underlyingSeries,"3",ObservationRole.DailySettlement),Select(settlementSeries,"0.3",ObservationRole.DailySettlement),
                Select(rateSeries[0],"-0.1",ObservationRole.Parameter),Select(rateSeries[1],"0",ObservationRole.Parameter)]).WithKnowledge(Guid.NewGuid(),at);
        var definition=new RateCurveDefinition(C("rates"),R("usd"),R("source"),
            RateConventionSet.Parse("actual_365_fixed","simple","linear_zero","none","decimal_per_year"),
            [new("182D",rateSeries[0],DateOnly.FromDateTime(horizon.UtcDateTime)),new("365D",rateSeries[1],DateOnly.FromDateTime(expiry.UtcDateTime))],Guid.NewGuid(),1);
        payment=new SidePaymentKey(option.Id,0,expiry,R("usd")){Timing=ValueTimingKind.Instant};
        var mapping=new CurrencyDiscountCurve(Guid.NewGuid(),R("usd"),definition);
        provider=new CurrencyDefaultDiscounting([payment],source,true,mapping);
        rolledFactor=provider.ResolveForValuation([payment],source,horizon,ClockChange.FrozenInputs).Single();
        numerical=OptionNumericalPolicies.Require(OptionNumericalPolicies.LeisenReimer);
        requests=FuturesOptionPricing.Requests(model,option.Series,FuturesOptionPricing.DailySettlement);
        built=model.Build(source,[requests.Underlying,requests.Settlement]);
        binding=FuturesOptionPricing.Prepare(option,built,source,provider,FuturesOptionPricing.DailySettlement,numerical,true,default);
        solved=Assert.IsType<SolvedVolatility>(binding.Calibration);
        receipt=binding.Receipt;
        trade=new Trade(Guid.NewGuid(),Guid.NewGuid(),[new(Guid.NewGuid(),option,new(D("1"),R("option_lot")))]);
        setup=new ValuationSetup(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,null){
            OptionBindings=ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty.Add(option.Id,binding)};
        var portfolio=ValuationPortfolio.FromTrades([trade],setup);
        var export=model.Compile(source,[requests.Underlying,requests.Settlement],false,built.Graph.Plan.Context);
        bindings=export.Points.Where(p=>p.Key.Use==InputUse.Variable).ToImmutableDictionary(p=>p.Key.Request,p=>p.Value);
        prepared=RiskEngine.PrepareConnected(ConnectedValuation.Prepare(built.Graph,source),bindings,[portfolio],built);
        pv=AmericanFuturesOptionModel.UnitPrice(option.Series.Terms,LatticeDecimal.Parse("3"),solved.Volatility,
            LatticeDecimal.From(rolledFactor.DiscountFactor),horizon,numerical,default).ToExact()*D("100");
        lifecycle=new LifecycleCurrencyDiscounting(mapping,source,RateDiscountTiming.Version,ClockChange.FrozenInputs);
        lifecycleBinding=binding with{Discounting=lifecycle};
        lifecyclePortfolio=ValuationPortfolio.FromTrades([trade],setup with{OptionBindings=ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty.Add(option.Id,lifecycleBinding)});
        owner=new AccountingPositionKey(trade.Id,trade.Instruments.Single().Id,trade.BookId);
        policy=new LifecycleProjectionPolicy(LifecycleProjectionPolicy.Version,LifecycleProjectionPolicy.Hold,LifecycleProjectionPolicy.PayAtDue,
            LifecycleProjectionPolicy.Nominal,LifecycleProjectionPolicy.Numerics,LifecycleProjectionPolicy.HeldNonPrice,LifecycleProjectionPolicy.DeclaredCurveExpiry,LifecycleProjectionPolicy.RetainPhysical);
        end=new LifecycleProjectionHorizon(new(Guid.NewGuid(),"synthetic_option_close",1),R("calendar"),[new(DateOnly.FromDateTime(horizon.UtcDateTime),horizon,0)]);
    }

    private ReferenceKey R(string code) => new(reference, code);
    private CurveKey C(string code) => new(revision, code);
    private static ExactDecimal D(string text) => ExactDecimal.Parse(text);
    private ExactMoney ExpectedValue => ExactMoney.FromMoney(new(pv, R("usd")));

    [Fact(DisplayName = "rolled LR resolution: independent nonflat DF1-to-discounted curve")]
    public void RolledFactorComesFromTheRetainedNonflatCurve()
    {
        var sourceFactor=Assert.Single(provider.Resolve([payment],source));
        // Independent rational curve oracle: D(0,H)=round18(1825/1734);
        // D(0,T)=1, so D(H,T)=round18(1/round18(1825/1734)).
        Assert.False(sourceFactor.DiscountFactor!=D("1")||rolledFactor.DiscountFactor!=D("0.950136986301369863")||
            rolledFactor.ClockRoll?.SourceFactor!=D("1")||!rolledFactor.Snapshot.HasSameInputs(source),"Unexpected retained nonflat rate curve.");
    }

    [Fact(DisplayName = "rolled LR resolution: actual conditional provider and unchanged source calibration")]
    public void RolledModelUsesTheConditionalFactorAndKeepsItsSourceCalibration()
    {
        Assert.True(prepared.DeclaredPriceSteps.IsEmpty,"The source LR tree at unit discount has no price step.");
        var rolled=RiskEngine.WithClock(prepared,new(horizon,ClockChange.FrozenInputs), cancellation: TestContext.Current.CancellationToken);
        var expected=AmericanFuturesOptionModel.PriceStep(option.Series.Terms,LatticeDecimal.Parse("3"),solved.Volatility,
            LatticeDecimal.From(rolledFactor.DiscountFactor),horizon,numerical)!.Value.ToExact();
        Assert.False(rolled.DeclaredPriceSteps.Count!=1||rolled.DeclaredPriceSteps.Single().Value!=expected||expected.CompareTo(default)<=0,
            "The rolled LR model lost its actual conditional-discount price step.");
        var value=RiskEngine.CalculateExact(rolled,[],RiskEngine.ExactNumericalPolicy, cancellation: TestContext.Current.CancellationToken).Groups.Single().BaseValues.Single().Value;
        Assert.False(value!=ExpectedValue||binding.Receipt!=receipt||!ReferenceEquals(rolled.Valuation.Snapshot,source)||!prepared.DeclaredPriceSteps.IsEmpty,
            "The actual rolled model resolution must retain original calibration, source and base metadata.");
    }

    // A lifecycle redeclaration consumes an exact H->expiry factor from the
    // original curve. It is not a generic frozen-clock roll receipt.
    [Fact(DisplayName = "rolled LR resolution: a lifecycle redeclaration consumes the exact conditional curve and keeps the original calibration")]
    public void LifecycleRedeclarationConsumesTheExactConditionalCurve()
    {
        var lifecycleFactor=Assert.Single(lifecycle.ResolveForValuation([payment],source,horizon,ClockChange.FrozenInputs));
        Assert.False(lifecycleFactor.ClockRoll is not null||lifecycleFactor.RateDefinition?.Timing?.CalculationAt!=horizon||
            lifecycleFactor.DiscountFactor!=rolledFactor.DiscountFactor,"The exact lifecycle factor lost its native conditional evidence.");
        var component=new SurvivingOption(owner,source,requests.Underlying,lifecyclePortfolio);
        var projection=LifecycleProjection.Prepare(model,source,end,policy,[component],[], cancellation: TestContext.Current.CancellationToken);
        Assert.False(projection.Evaluate("option",[], TestContext.Current.CancellationToken).Values.Single().ResidualValue!=ExpectedValue||lifecycleBinding.Receipt!=receipt,
            "Lifecycle option PV must consume the exact conditional curve and preserve its original reference calibration.");
    }

    [Fact(DisplayName = "rolled LR resolution: lifecycle factors changed from their source evidence are refused")]
    public void ChangedLifecycleFactorsAreRefused()
    {
        void LifecycleValue(ISideDiscounting selected)
        {
            var changedPortfolio=ValuationPortfolio.FromTrades([trade],setup with{OptionBindings=ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty.Add(option.Id,binding with{Discounting=selected})});
            _=LifecycleProjection.Prepare(model,source,end,policy,[new SurvivingOption(owner,source,requests.Underlying,changedPortfolio)],[]).Evaluate("changed",[]);
        }
        Rejects.Code("risk_dependency",()=>LifecycleValue(new Changed(lifecycle,f=>f with{Snapshot=source with{Id=Guid.NewGuid()}})));
        Rejects.Code("discount_curve",()=>LifecycleValue(new Changed(lifecycle,f=>f with{RateDefinition=null})));
        Rejects.Code("discount_timing",()=>LifecycleValue(new Changed(lifecycle,f=>f with{RateDefinition=f.RateDefinition! with{
            Timing=f.RateDefinition.Timing! with{CalculationAt=horizon.AddTicks(10)}}})));
        Rejects.Code("discount_curve",()=>LifecycleValue(new Changed(lifecycle,f=>f with{DiscountFactor=D("1")})));
    }

    [Fact(DisplayName = "rolled LR resolution: clock rolls outside the declared provider, coverage or dependencies are refused")]
    public void UnsupportedClockRollsAreRefused()
    {
        var generic=RiskEngine.PrepareConnected(ConnectedValuation.Prepare(built.Graph,source, cancellation: TestContext.Current.CancellationToken),bindings,[lifecyclePortfolio],built, cancellation: TestContext.Current.CancellationToken);
        Rejects.Code("option_context",()=>RiskEngine.CalculateExact(RiskEngine.WithClock(generic,new(horizon,ClockChange.FrozenInputs)),[],RiskEngine.ExactNumericalPolicy));
        Rejects.Code("valuation_time_coverage",()=>RiskEngine.WithClock(prepared,new(expiry,ClockChange.FrozenInputs)));
        var changed=binding with{Discounting=new Changed(provider,f=>f with{Snapshot=source with{Id=Guid.NewGuid()}})};
        var changedPortfolio=ValuationPortfolio.FromTrades([trade],setup with{OptionBindings=ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty.Add(option.Id,changed)});
        var changedPrepared=RiskEngine.PrepareConnected(ConnectedValuation.Prepare(built.Graph,source, cancellation: TestContext.Current.CancellationToken),bindings,[changedPortfolio],built, cancellation: TestContext.Current.CancellationToken);
        Rejects.Code("risk_dependency",()=>RiskEngine.WithClock(changedPrepared,new(horizon,ClockChange.FrozenInputs)));
        var escape=new ResolutionEscape(Guid.NewGuid(),requests.Underlying,futureQuote,payment,at,expiry);
        var escaped=ValuationPortfolio.FromTrades([new(Guid.NewGuid(),Guid.NewGuid(),[new(Guid.NewGuid(),escape,new(D("1"),R("quantity")))])],
            new(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,null));
        Rejects.Code("risk_dependency",()=>RiskEngine.PrepareConnected(ConnectedValuation.Prepare(built.Graph,source),bindings,[escaped],built));
    }

    private sealed record SurvivingOption(AccountingPositionKey Owner,MarketSnapshot SourceSnapshot,CurveRequest Market,ValuationPortfolio Portfolio):ILifecycleProjection
    {
        public string Implementation=>"synthetic_surviving_option_v1";
        public ReferenceKey Currency=>Portfolio.Instruments.Single().Currency;
        public ImmutableArray<CurveRequest> Dependencies=>[Market];
        public LifecycleProjectionState Opening=>new([Portfolio],[]);
        public ImmutableArray<LifecycleProjectionEvent> Events=>[];
        public ImmutableArray<LifecycleProjectionEvent> EventsFor(DateTimeOffset horizon)=>[];
        public LifecycleProjectionState Apply(LifecycleProjectionEvent occurrence,LifecycleProjectionState state,LifecycleProjectionContext context)=>throw new NotSupportedException();
    }
    private sealed class Changed(ISideDiscounting source,Func<SidePaymentFactor,SidePaymentFactor> change):ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> keys,MarketSnapshot snapshot)=>source.Resolve(keys,snapshot);
        public ImmutableArray<SidePaymentFactor> ResolveForValuation(ImmutableArray<SidePaymentKey> keys,MarketSnapshot snapshot,DateTimeOffset at,string? policy)=>
            [..source.ResolveForValuation(keys,snapshot,at,policy).Select(f=>at==snapshot.ValuationAt?f:change(f))];
    }
    private sealed record ResolutionEscape:SidedInstrument
    {
        private readonly CurveRequest market;private readonly QuoteSpecification quote;private readonly SidePaymentKey payment;private readonly DateTimeOffset from,until;
        public ResolutionEscape(Guid id,CurveRequest market,QuoteSpecification quote,SidePaymentKey payment,DateTimeOffset from,DateTimeOffset until):base(id,[new(new ResolutionSide(id,market,quote),D("1"))])
        {(this.market,this.quote,this.payment,this.from,this.until)=(market,quote,payment,from,until);}
        public override ReferenceKey Currency=>quote.Currency;
        public override Quantity UnitQuantity=>new(D("1"),quote.Quantity);
        public override bool SupportsQuantityScaling=>true;
        public override UnitPricingContract Declare(UnitValuationContext context)=>new(Id,"synthetic_resolution_fence_v1",[market],quote.Quantity,quote.Currency)
            {Time=ValuationTimeDependency.Between(from,until)};
        public override ImmutableArray<DeclaredPriceStep> ResolvePriceSteps(UnitValuationContext context,UnitPricingContract declaration)
        {_=context.Inputs.Discounts([payment]);return [];}
    }
    [EconomicDefinition("synthetic_resolution_side_v1")]
    private sealed record ResolutionSide : ValueSide
    {
        private readonly CurveRequest request;
        internal ResolutionSide(Guid id,CurveRequest request,QuoteSpecification quote)
            :base(id,quote.Currency,new(D("1"),quote.Quantity),"synthetic_resolution_side_v1",[new(0,ComponentKind.Holding,null,null,null,null,request)])
        {this.request=request;}
        public override System.Collections.Immutable.ImmutableArray<CurveRequest> Dependencies=>[request];
        protected override System.Collections.Immutable.ImmutableArray<ScheduleRowValue> Evaluate(SideValuationContext context,IReadOnlyList<ScheduleRow> rows)=>
            throw new Exception("The deliberately invalid resolution declaration must refuse before Side PV.");
    }
}
