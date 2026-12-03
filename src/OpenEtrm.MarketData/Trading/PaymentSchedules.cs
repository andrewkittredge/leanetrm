using System.Collections.Immutable;
using OpenEtrm.Shared.Numerics;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.MarketData.Trading;

public enum ValueTimingKind { UtcPaymentDay = 1, Instant }

public readonly record struct SidePaymentKey(Guid SideId, int Ordinal, DateTimeOffset PaymentAt, ReferenceKey Currency)
{
    public ValueTimingKind Timing { get; init; } = ValueTimingKind.UtcPaymentDay;
    public bool OnPaymentDay(DateTimeOffset at)=>Timing==ValueTimingKind.UtcPaymentDay&&PaymentDatePolicy.SameDay(PaymentAt,at);
    public bool ReachedValuationBoundary(DateTimeOffset at)=>Timing==ValueTimingKind.Instant?PaymentAt<=at:PaymentDatePolicy.IsOverdue(PaymentAt,at);
    public void RequireUndue(MarketSnapshot snapshot)
    {
        if(snapshot is null)throw new MarketDataException("side_context","An explicit valuation snapshot is required.");
        if(!Enum.IsDefined(Timing) || SideId==Guid.Empty || Ordinal<0 || !TradingInstant.IsSupported(PaymentAt) || Currency.Revision.CatalogId==Guid.Empty ||
            Currency.Revision.RevisionId==Guid.Empty || string.IsNullOrWhiteSpace(Currency.Code))
            throw new MarketDataException("side_payment_factors","Supply an exact side, ordinal, UTC value instant and currency reference.");
        if(ReachedValuationBoundary(snapshot.ValuationAt))throw new MarketDataException("side_payment_due","An overdue side value requires explicit lifecycle treatment, not a discount factor.");
    }
}
public sealed record IndexPriceLookup(PriceSettlementSelection Settlement, QuoteSpecification Quote, CurveRequest Market,
    MarketContract Contract, Quantity? AveragingQuantity, IndexFixing? Fixing = null,
    CustomCurveProjectionBinding? CustomProjection = null,ProjectionDelivery? ProjectionInterval=null)
{
    public bool PublishedWhenAvailable { get; init; }
    public ReferenceKey Index => Settlement.SelectedIndex;
    public ProjectionDelivery ForecastDelivery
    {
        get
        {
            var interval=ProjectionInterval??new(Contract.DeliveryFrom,Contract.DeliveryTo);
            if(interval.From>=interval.To||interval.From<Contract.DeliveryFrom||interval.To>Contract.DeliveryTo)
                throw new MarketDataException("custom_projection","The forecast query must retain a positive interval within its declared observation contract.");
            return interval;
        }
    }
    public CurveRequest ProjectionRequest => CustomProjection is {} binding?
        binding.Selection==CustomCurveProjectionBinding.ContainingDeliverySelection?binding.Request(Market,ForecastDelivery):
            ProjectionInterval is not null?throw new MarketDataException("custom_projection","An explicit forecast interval requires whole-interval selection."):binding.Request(Market):
        ProjectionInterval is not null?throw new MarketDataException("custom_projection","An explicit forecast interval requires its selected curve binding."):Market;
}
public enum SchedulePriceState { Fixed = 1, Projected, Actual }
public enum DiscountFactorSource { Explicit = 1, CurrencyDefault, Undiscounted, PaymentDay }
public sealed record DiscountClockRoll(string Policy,DateTimeOffset CalculationAt,ExactDecimal SourceFactor,
    ExactDecimal AnchorFactor,ImmutableArray<ObservationKey> AnchorObservations)
{
    public string NumericalPolicy=>RateCurveMath.DiscountRatioPolicy;
}

public sealed record SidePaymentFactor(SidePaymentKey Payment, ExactDecimal DiscountFactor,
    MarketSnapshot Snapshot, DiscountFactorSource Source)
{
    public RateDiscountDefinition? RateDefinition { get; init; }
    public DiscountClockRoll? ClockRoll {get;init;}
    internal bool HasValidPaymentDayTerms(DateTimeOffset calculationAt)
    {
        if(Snapshot is null||!Enum.IsDefined(Source)||!Enum.IsDefined(Payment.Timing)||
            ClockRoll is {} roll&&roll.CalculationAt!=calculationAt||
            ClockRoll is null&&calculationAt!=Snapshot.ValuationAt&&RateDefinition?.Timing is null)return false;
        var today=Payment.OnPaymentDay(calculationAt);
        return (!today||DiscountFactor==ExactDecimal.Parse("1"))&&
            (Source!=DiscountFactorSource.PaymentDay||today&&DiscountFactor==ExactDecimal.Parse("1")&&RateDefinition is null);
    }
}

public sealed record DiscountInput(SidePaymentKey Payment,[property:System.Text.Json.Serialization.JsonIgnore] ISideDiscounting Provider)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MarketSnapshot? Source{get;init;}
    internal bool SameSource(DiscountInput other)=>Source is null?other.Source is null:Source.HasSameInputs(other.Source);
    internal int SourceHash()=>Source is null?0:HashCode.Combine(Source.Id,Source.Definitions,Source.ValuationAt,Source.MarketCutoff,Source.SelectionPolicy,Source.Knowledge);
}

public interface ISideDiscounting
{
    ImmutableArray<SidePaymentFactor> ResolveForValuation(ImmutableArray<SidePaymentKey> payments,MarketSnapshot source,
        DateTimeOffset calculationAt,string? clockPolicy) => calculationAt==source.ValuationAt?Resolve(payments,source):
        throw new MarketDataException("discount_roll_unsupported","The selected discount provider cannot roll its retained inputs.");
    ImmutableArray<SidePaymentFactor> Resolve(SidePaymentSchedule schedule, MarketSnapshot snapshot) =>
        Resolve(schedule.Payments.Select(p=>p.Key).ToImmutableArray(),snapshot);
    ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> payments,MarketSnapshot snapshot);
}

// Explicit scalar discounting is an arithmetic input, not currency-default
// resolution. The latter is supplied by the rates operation under its context.
public sealed class ExplicitDiscounting : ISideDiscounting
{
    private readonly ExactDecimal factor;
    private readonly DiscountFactorSource source;
    internal bool Undiscounted => source == DiscountFactorSource.Undiscounted;
    public ExplicitDiscounting(ExactDecimal factor, DiscountFactorSource source)
    {
        if (factor.CompareTo(default) <= 0 || source is not (DiscountFactorSource.Explicit or DiscountFactorSource.Undiscounted) ||
            source == DiscountFactorSource.Undiscounted && factor != ExactDecimal.Parse("1"))
            throw new MarketDataException("side_payment_factors", "Supply a positive explicit factor; explicitly undiscounted payments require one.");
        this.factor = factor; this.source = source;
    }
    public ImmutableArray<SidePaymentFactor> ResolveForValuation(ImmutableArray<SidePaymentKey> payments,MarketSnapshot snapshot,
        DateTimeOffset calculationAt,string? clockPolicy)
    {
        if(calculationAt==snapshot.ValuationAt)return Resolve(payments,snapshot);
        if(clockPolicy!=ClockChange.FrozenInputs||!TradingInstant.IsSupported(calculationAt)||calculationAt<snapshot.ValuationAt)
            throw new MarketDataException("scenario_clock","Supply an explicit supported frozen-input clock roll.");
        if(source!=DiscountFactorSource.Undiscounted)
            throw new MarketDataException("discount_roll_unsupported","A scalar discount factor does not define a dated curve roll.");
        var factors=Resolve(payments,snapshot);
        if(payments.Any(p=>p.ReachedValuationBoundary(calculationAt)))throw new MarketDataException("valuation_time_event","The clock crosses a payment event.");
        return [..factors.Select(f=>f with{ClockRoll=new(clockPolicy,calculationAt,f.DiscountFactor,ExactDecimal.Parse("1"),[])})];
    }
    public ImmutableArray<SidePaymentFactor> Resolve(SidePaymentSchedule schedule, MarketSnapshot snapshot) =>
        Resolve(schedule.Payments.Select(p=>p.Key).ToImmutableArray(),snapshot);
    public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> payments,MarketSnapshot snapshot)
    {
        SideValuationContext.Validate(snapshot,this);
        if(payments.IsDefault || payments.Distinct().Count()!=payments.Length)
            throw new MarketDataException("side_payment_factors","Supply distinct exact side value keys.");
        foreach(var payment in payments)payment.RequireUndue(snapshot);
        return payments.Select(p=>new SidePaymentFactor(p,p.OnPaymentDay(snapshot.ValuationAt)?ExactDecimal.Parse("1"):factor,snapshot,
            source!=DiscountFactorSource.Undiscounted&&p.OnPaymentDay(snapshot.ValuationAt)?DiscountFactorSource.PaymentDay:source)).ToImmutableArray();
    }
}

public sealed record SchedulePriceTerm
{
    public static SchedulePriceTerm FromLookup(IndexPriceLookup lookup)=>new(ExactDecimal.Parse("1"),null,lookup);
    public static SchedulePriceTerm FromAssessment(AssessmentPriceLookup lookup)=>new(ExactDecimal.Parse("1"),lookup,null);
    // Preparation preserves the consumer's explicit delivery-mark contract. A
    // published payment fixing is not required to qualify its physical mark.
    public bool UsesDeliveryMark { get; init; }
    public ExactDecimal Weight { get; }
    public FixedPriceTerm? FixedPrice { get; }
    public DateOnly? FixedPriceDate { get; }
    public IndexPriceLookup? Lookup { get; }
    public ContractObservationLookup? ContractObservation { get; }
    public AssessmentPriceLookup? Assessment { get; }
    public UnitPrice? Spread { get; }
    internal SchedulePriceTerm(ExactDecimal weight, UnitPrice? fixedPrice, IndexPriceLookup? lookup,UnitPrice? spread=null)
    {
        if (weight.CompareTo(default) <= 0 || (fixedPrice is null) == (lookup is null))
            throw new MarketDataException("schedule_price", "A price term requires a positive weight and exactly one fixed price or exact index lookup.");
        if(spread is not null&&(lookup is null||spread.Unit!=PriceUnit.FromQuote(lookup.Quote)))throw new MarketDataException("swap_spread","A floating spread requires its exact index price unit.");
        Weight = weight; FixedPrice = fixedPrice is null?null:new FlatPrice(fixedPrice); Lookup = lookup; Spread=spread;
    }
    internal SchedulePriceTerm(ExactDecimal weight,ContractObservationLookup lookup,UnitPrice? spread=null)
    {
        lookup.Validate();
        if(weight.CompareTo(default)<=0||spread is not null&&spread.Unit!=PriceUnit.FromQuote(lookup.Quote))
            throw new MarketDataException("schedule_price","An observation requires positive weight and an exact quote spread.");
        Weight=weight;ContractObservation=lookup;Spread=spread;
    }
    internal SchedulePriceTerm(ExactDecimal weight,FixedPriceTerm fixedPrice,DateOnly operatingDate)
    {
        if(weight.CompareTo(default)<=0||fixedPrice is null)
            throw new MarketDataException("schedule_price","A fixed price reference requires an exact term, operating date and positive weight.");
        Weight=weight;FixedPrice=fixedPrice;FixedPriceDate=operatingDate;
    }
    internal SchedulePriceTerm(ExactDecimal weight,AssessmentPriceLookup lookup,UnitPrice? spread)
    {
        if(lookup is null || weight.CompareTo(default)<=0 || spread is not null && spread.Unit!=PriceUnit.FromQuote(lookup.Assessment.Quote))
            throw new MarketDataException("schedule_price","Retain a positive assessment weight and an explicit differential in the exact quote unit.");
        Weight=weight;Assessment=lookup;Spread=spread;
    }
}

// Each original target interval remains linked to the exact term priced once.
// Several applications may deliberately reference the same observation term.
public sealed record SchedulePriceApplication
{
    public SidePaymentKey Payment { get; }
    public DateOnly TargetFrom { get; }
    public DateOnly TargetTo { get; }
    public int PriceOrdinal { get; }
    public SchedulePriceTerm Price { get; }
    public ExactDecimal Weight { get; }
    public string MappingRule { get; }
    internal SchedulePriceApplication(SidePaymentKey payment,FloatingObservationApplication application,SchedulePriceTerm price)
    {
        Payment=payment;TargetFrom=application.TargetFrom;TargetTo=application.TargetTo;
        PriceOrdinal=application.ObservationOrdinal;Price=price;Weight=application.Weight;MappingRule=application.MappingRule;
    }
    internal SchedulePriceApplication Rebind(SidePaymentKey payment)=>new(payment,
        new(TargetFrom,TargetTo,PriceOrdinal,Weight,MappingRule),Price);
}

internal sealed record DatedScheduleRow
{
    internal RetainedScheduleRowReference? RetainedReference { get; init; }
    public SidePaymentKey Key { get; }
    public Guid SideId => Key.SideId;
    public int Ordinal { get; }
    public ScheduleDeliveryWindow DeliveryWindow { get; }
    public ScheduleQuantityReference QuantityReference { get; }
    public DateOnly DeliveryFrom { get; }
    public DateOnly DeliveryTo { get; }
    public DateTimeOffset PaymentAt => Key.PaymentAt;
    public DateOnly PaymentDate => DateOnly.FromDateTime(PaymentAt.UtcDateTime);
    public GeneratedPaymentDate? GeneratedDate { get; }
    public PaymentRule? PaymentConvention { get; }
    public ReferenceKey Currency => Key.Currency;
    public Quantity UnitQuantity { get; }
    // Allocation per external strip unit; fractions remain exact through cash/PV.
    private readonly ExactQuantity? allocation;
    public ExactQuantity AllocatedQuantity => allocation??throw new MarketDataException("schedule_quantity_reference","An interval row's quantity is resolved from its declared source in the valuation graph.");
    public DateTimeOffset? FirstFixingAt { get; }
    public FloatingAveraging? Averaging { get; }
    public SwapObservationCalendar? Calendar { get; }
    public ImmutableArray<SchedulePriceTerm> Prices { get; }
    public ImmutableArray<SchedulePriceApplication> Applications { get; }
    public string Implementation { get; }
    internal DatedScheduleRow(Guid sideId, DateOnly from, DateOnly to, DateTimeOffset paymentAt,
        ReferenceKey currency, Quantity unitQuantity, DateTimeOffset? firstFixingAt,
        FloatingAveraging? averaging, SwapObservationCalendar? calendar,
        ImmutableArray<SchedulePriceTerm> prices, string implementation,ImmutableArray<FloatingObservationApplication> applications,
        string mappingRule,GeneratedPaymentDate? generatedDate=null,PaymentRule? paymentConvention=null)
    {
        if((generatedDate is null)!=(paymentConvention is null))throw new MarketDataException("payment_rule","Generated dates retain their originating payment convention.");
        PaymentConvention=paymentConvention; GeneratedDate=generatedDate; Key = new(sideId, 0, paymentAt, currency); DeliveryFrom = from; DeliveryTo = to;DeliveryWindow=new DatedScheduleWindow(from,to);
        UnitQuantity = unitQuantity; allocation = new(1, 1, unitQuantity.Specification); QuantityReference=new ContractualScheduleQuantity(allocation); FirstFixingAt = firstFixingAt;
        Averaging = averaging; Calendar = calendar; Prices = prices; Implementation = implementation;
        if(prices.IsDefaultOrEmpty||applications.IsDefaultOrEmpty||string.IsNullOrWhiteSpace(mappingRule)||
            applications.Any(a=>a is null||a.ObservationOrdinal<0||a.ObservationOrdinal>=prices.Length||
                a.TargetFrom<from||a.TargetTo>to||a.TargetFrom>=a.TargetTo||a.Weight.CompareTo(default)<=0||a.MappingRule!=mappingRule)||
            prices.Where((p,n)=>p is null||p.Weight.ScaledValue!=applications.Where(a=>a.ObservationOrdinal==n)
                .Aggregate(System.Numerics.BigInteger.Zero,(sum,a)=>sum+a.Weight.ScaledValue)).Any())
            throw new MarketDataException("side_price_applications","Every exact price term requires its complete positive target applications and mapping rule.");
        Applications=applications.Select(a=>new SchedulePriceApplication(Key,a,prices[a.ObservationOrdinal])).ToImmutableArray();
    }
    internal DatedScheduleRow(DatedScheduleRow period, Guid sideId, int ordinal, ExactQuantity allocation)
        : this(sideId, period.DeliveryFrom, period.DeliveryTo, period.PaymentAt, period.Currency,
            period.UnitQuantity, period.FirstFixingAt, period.Averaging, period.Calendar, period.Prices,
            period.Implementation,period.Applications.Select(a=>new FloatingObservationApplication(a.TargetFrom,a.TargetTo,a.PriceOrdinal,a.Weight,a.MappingRule)).ToImmutableArray(),
            period.Applications[0].MappingRule,period.GeneratedDate, period.PaymentConvention)
    {
        if (allocation.Specification != UnitQuantity.Specification || allocation.NumeratorValue.Sign <= 0 || ordinal < 0)
            throw new MarketDataException("monthly_quantity_basis", "Each monthly payment requires a positive exact allocation in the leg quantity unit.");
        Key = new(sideId, ordinal, period.PaymentAt, period.Currency); Ordinal=ordinal;this.allocation = allocation;QuantityReference=new ContractualScheduleQuantity(allocation);
        Applications=Applications.Select(a=>a.Rebind(Key)).ToImmutableArray();
    }
}

public sealed record ResolvedSchedulePrice
{
    public SchedulePriceTerm Term { get; }
    public ExactUnitPrice ExactPrice { get; }
    public UnitPrice Price => ExactPrice.ToUnitPriceExact();
    public ImmutableHashSet<ObservationKey> Lineage { get; }
    public SchedulePriceState State { get; }
    public PriceSettlementSelection? Settlement => Term.Lookup?.Settlement;
    internal ResolvedSchedulePrice(SchedulePriceTerm term, UnitPrice price, ImmutableHashSet<ObservationKey> lineage,
        SchedulePriceState? state = null)
        : this(term, ExactUnitPrice.FromPrice(price), lineage, state) { }
    internal ResolvedSchedulePrice(SchedulePriceTerm term, ExactUnitPrice price, ImmutableHashSet<ObservationKey> lineage,
        SchedulePriceState? state = null)
    { Term = term; ExactPrice = price; Lineage = lineage; State = state ?? (term.FixedPrice is null ? SchedulePriceState.Projected : SchedulePriceState.Fixed); }
}

// No instrument, direction or trade quantity is available to a side valuation.
// It consumes only its own schedule, declared prices and explicit discount inputs.
public sealed partial class SideValuationContext
{
    private readonly PricingInputs? pricingInputs;
    internal SignedRatio ExerciseVolatility(VolatilityInput input) => pricingInputs is null ? input.Ratio : pricingInputs.Volatility(input.Id);
    public PricingInputs Inputs=>pricingInputs??throw new MarketDataException("risk_dependency","This Side requires its declared unit valuation inputs.");
    private Dictionary<Side,SideValuation> sideValues=new(ReferenceEqualityComparer.Instance);
    private SideValuationContexts? sharedSides;
    private UnitPricingContract? sharedDeclaration;
    internal int EvaluatedSides=>sideValues.Count+RetainedOccurrenceCalculations;
    internal ISideDiscounting? DiscountingOrNull=>discounting;
    internal ContractObservationPricing? ObservationPricing=>observationPricing;
    internal ConnectedScenario? ObservationScenario=>observationScenario;
    internal bool ArePermitted(ImmutableArray<CurveRequest> requests)=>permitted is null||requests.All(permitted.Contains);
    internal SideValuationContext WithSharedSides(SideValuationContexts owner,UnitPricingContract declaration)
    {
        var copy=(SideValuationContext)MemberwiseClone();
        copy.sideValues=new(ReferenceEqualityComparer.Instance);
        copy.sharedSides=owner;
        copy.sharedDeclaration=declaration;
        return copy;
    }
    internal void ClearSharedSides(){sharedSides=null;sharedDeclaration=null;}
    internal bool OwnsSharedSide(SideValuation value)=>
        sharedSides is not null&&ReferenceEquals(sharedSides,value.Context.sharedSides)&&
        ReferenceEquals(discounting,value.Context.discounting)&&
        unitEvaluation is not null&&value.Context.unitEvaluation is not null&&
        unitEvaluation.CalculationAt==value.Context.unitEvaluation.CalculationAt&&
        unitEvaluation.IsLifecycleProjection==value.Context.unitEvaluation.IsLifecycleProjection&&
        unitEvaluation.Measure==value.Context.unitEvaluation.Measure&&
        BindingState is null&&value.Context.BindingState is null&&
        RetainedPrograms is null&&value.Context.RetainedPrograms is null&&
        operatingQuantities is null&&value.Context.operatingQuantities is null&&
        Interval is null&&value.Context.Interval is null&&
        GasExecution is null&&value.Context.GasExecution is null&&
        CrudeExecution is null&&value.Context.CrudeExecution is null&&
        LngExecution is null&&value.Context.LngExecution is null&&
        Snapshot.HasSameInputs(value.Context.Snapshot)&&ScenarioId==value.Context.ScenarioId&&
        CurveNumericalPolicy==value.Context.CurveNumericalPolicy&&
        ReferenceEquals(observationPricing,value.Context.observationPricing)&&
        ReferenceEquals(observationScenario,value.Context.observationScenario);
    private bool CanShare(Side side,out DefinitionIdentity economics)
    {
        if(sharedSides is null||sharedDeclaration is null||unitEvaluation is null||
            BindingState is not null||RetainedPrograms is not null||operatingQuantities is not null||
            Interval is not null||GasExecution is not null||CrudeExecution is not null||LngExecution is not null||
            side is Gas.GasTransportDirectRightsSide||!side.TryEconomicIdentity(out economics))
        {economics=null!;return false;}
        return true;
    }
    internal SideValuation Evaluate(Side side)
    {
        if(sideValues.TryGetValue(side,out var value))return value;
        if(CanShare(side,out var economics)&&sharedSides!.TryGetShared(this,side,economics,sharedDeclaration!,out var shared))
            return shared;
        value=side.PV(this);
        sideValues.Add(side,value);
        if(CanShare(side,out var cachedEconomics))
            sharedSides!.RecordShared(this,side,cachedEconomics,sharedDeclaration!,value);
        return value;
    }
    private readonly CurveBuild? market;
    private readonly ImmutableHashSet<CurveRequest>? permitted;
    private readonly ISideDiscounting? discounting;
    private readonly Func<CurveRequest,ExactUnitPrice>? exactPrices;
    private readonly Func<CurveRequest,ImmutableHashSet<ObservationKey>>? exactLineage;
    private readonly string? connectedNumericalPolicy;
    private readonly string? connectedScenarioId;
    private readonly bool baseScenario=true;
    internal bool IsBaseScenario=>baseScenario&&observationScenario?.ParentId is null;
    public MarketSnapshot Snapshot { get; }
    public ISideDiscounting Discounting => discounting??throw new MarketDataException("side_context","Supply this instrument's explicit payment discount inputs.");
    public string CurveNumericalPolicy => connectedNumericalPolicy??ConnectedCurves.NumericalPolicy;
    public string? ScenarioId=>observationScenario?.Id??connectedScenarioId;
    public SideValuationContext(MarketSnapshot snapshot, ISideDiscounting discounting)
    {
        Validate(snapshot,discounting);
        Snapshot = snapshot; this.discounting = discounting;
    }
    internal static void Validate(MarketSnapshot snapshot,ISideDiscounting discounting)
    {
        if (snapshot is null || snapshot.Id == Guid.Empty || snapshot.Definitions.CatalogId == Guid.Empty ||
            snapshot.Definitions.RevisionId == Guid.Empty || !TradingInstant.IsSupported(snapshot.ValuationAt) ||
            !TradingInstant.IsSupported(snapshot.MarketCutoff) || snapshot.MarketCutoff > snapshot.ValuationAt ||
            snapshot.SelectionPolicy != InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering || !snapshot.HasCoherentSelections() || discounting is null)
            throw new MarketDataException("side_context", "An exact supported snapshot and explicit side discounting operation are required.");
    }
    public SideValuationContext(CurveBuild market, ISideDiscounting discounting)
        : this(market?.Snapshot ?? throw new MarketDataException("swap_context", "A compiled market scenario is required."), discounting)
    {
        this.market = market;
        var pricing = market.Pricing;
        permitted = market.Requests.ToImmutableHashSet();
        exactPrices = request => pricing.Price(request, default);
        exactLineage = request => pricing.Lineage(request, default);
        connectedNumericalPolicy = pricing.NumericalPolicy;
        connectedScenarioId = pricing.ScenarioId;
        baseScenario=market.Graph.ParentId is null;
    }
    // Connected calculations retain the same pricer contract and dependency
    // fence. Rational inputs are resolved on demand under their active scenario.
    internal SideValuationContext(MarketSnapshot snapshot,ISideDiscounting? discounting,
        ImmutableArray<CurveRequest> dependencies,Func<CurveRequest,ExactUnitPrice> exactPrices,string numericalPolicy,string scenarioId,bool baseScenario,PricingInputs? inputs=null)
    {
        Snapshot=snapshot;this.discounting=discounting;this.exactPrices=exactPrices;pricingInputs=inputs;
        permitted=dependencies.ToImmutableHashSet();
        connectedNumericalPolicy=numericalPolicy;connectedScenarioId=scenarioId;this.baseScenario=baseScenario;
    }
    internal SideValuationContext(CurveBuild authority, ISideDiscounting? discounting,
        IEnumerable<CurveRequest> dependencies, Func<CurveRequest,ExactUnitPrice> exactPrices,
        Func<CurveRequest,ImmutableHashSet<ObservationKey>> lineage, string numericalPolicy, string scenarioId,bool baseScenario,PricingInputs? inputs=null)
        : this(authority.Snapshot, discounting, dependencies.ToImmutableArray(), exactPrices, numericalPolicy, scenarioId,baseScenario,inputs)
    {
        market = authority; exactLineage = lineage;
    }
    public UnitPrice Price(CurveRequest request) => ExactPrice(request).ToUnitPriceExact();
    public ExactUnitPrice ExactPrice(CurveRequest request)
    {
        if(permitted is not null&&!permitted.Contains(request))
            throw new MarketDataException("risk_dependency","An instrument requested an undeclared market input.");
        return exactPrices is not null?exactPrices(request):
            throw new MarketDataException("risk_dependency","An instrument's declared market input is unavailable.");
    }
    private ContractObservationPricing? observationPricing;
    private ConnectedScenario? observationScenario;
    public SideValuationContext WithContractObservations(ContractObservationPricing pricing,ConnectedScenario scenario)
    {
        if(pricing is null||scenario is null||pricing.Plan.Context.ValuationAt!=Snapshot.ValuationAt||pricing.Plan.Context.MarketAsOf!=Snapshot.MarketCutoff)
            throw ContractObservationLookup.Invalid();
        var copy=(SideValuationContext)MemberwiseClone();copy.observationPricing=pricing;copy.observationScenario=scenario;return copy;
    }
    internal ResolvedSchedulePrice Resolve(SchedulePriceTerm term)
    {
        if (term.FixedPrice is { } fixedPrice) return new(term, fixedPrice.At(term.FixedPriceDate??
            (fixedPrice is FlatPrice?DateOnly.MinValue:throw new MarketDataException("schedule_price","A dated fixed price term requires its operating date."))), []);
        if(term.ContractObservation is not null || term.Assessment is not null)
        {
            var observation=term.ContractObservation??term.Assessment!.Select(Snapshot.ValuationAt);
            var sampled=(observationPricing??throw ContractObservationLookup.Invalid()).Resolve(observation,observationScenario!);
            return new(term,term.Spread is {} adder?sampled.Price.Add(ExactUnitPrice.FromPrice(adder)):sampled.Price,sampled.Lineage,sampled.State);
        }
        if (market is null) throw new MarketDataException("side_market_inputs", "This side requires its declared built commodity market inputs.");
        var lookup = term.Lookup!;
        var selected = PeriodPriceSelector.Resolve(market, lookup, ExactPrice, request =>
            exactLineage is not null ? exactLineage(request) : throw new MarketDataException("risk_dependency", "The selected projection lineage is unavailable."));
        return new(term,term.Spread is {} spread?selected.Price.Add(ExactUnitPrice.FromPrice(spread)):selected.Price,selected.Lineage,selected.State);
    }
}

public sealed record SideResetValue
{
    public ResolvedSchedulePrice Price { get; }
    public ExactMoney CashContribution { get; }
    internal SideResetValue(ResolvedSchedulePrice price,ExactMoney cashContribution)
    {Price=price;CashContribution=cashContribution;}
}

public sealed record SideApplicationValue
{
    public SchedulePriceApplication Application { get; }
    public ResolvedSchedulePrice Price { get; }
    public ExactMoney CashContribution { get; }
    internal SideApplicationValue(SchedulePriceApplication application,ResolvedSchedulePrice price,ExactMoney cash)
    {Application=application;Price=price;CashContribution=cash;}
}

public record SidePaymentCash
{
    public ScheduleRow Plan { get; }
    public ImmutableArray<ResolvedSchedulePrice> Prices { get; }
    public ExactMoney CashAmount { get; }
    public ImmutableArray<SideResetValue> Resets { get; }
    public ImmutableArray<SideApplicationValue> Applications { get; }
    // The sum may exceed the entered-decimal range while its mean remains valid.
    public string ObservationWeightTotal { get; }
    internal SidePaymentCash(ScheduleRow plan, ImmutableArray<ResolvedSchedulePrice> prices)
    {
        Plan = plan; Prices = prices;
        var weight = prices.Aggregate(System.Numerics.BigInteger.Zero, (sum, price) => sum + price.Term.Weight.ScaledValue);
        ObservationWeightTotal=new AmountFormat(18,CashTieRule.ToEven,false,true)
            .FormatFraction(weight,ExactDecimal.WorkingScale);
        if (prices.Any(p => p.ExactPrice.Unit.Currency != plan.Currency || p.ExactPrice.Unit.Quantity != plan.UnitQuantity.Specification))
            throw new MarketDataException("unit_mismatch", "Scheduled cash requires the exact payment currency and quantity basis.");
        Applications=plan.Applications.Select(application=>
        {
            var price=prices[application.PriceOrdinal];
            var cash=ExactMoney.FromFraction(price.ExactPrice.NumeratorValue*application.Weight.ScaledValue,
                price.ExactPrice.DenominatorValue*weight,plan.Currency)
                .Scale(price.ExactPrice.Unit.Multiplier).Scale(plan.UnitQuantity.Amount)
                .Scale(plan.AllocatedQuantity,plan.UnitQuantity.Specification);
            return new SideApplicationValue(application,price,cash);
        }).ToImmutableArray();
        Resets=prices.Select((price,n)=>new SideResetValue(price,Applications.Where(a=>a.Application.PriceOrdinal==n)
            .Select(a=>a.CashContribution).Aggregate((a,b)=>a.Add(b)))).ToImmutableArray();
        CashAmount=Applications.Select(a=>a.CashContribution).Aggregate((a,b)=>a.Add(b));
    }
    private SidePaymentCash(SidePaymentCash value,ExactDecimal factor)
    {
        Plan=value.Plan;Prices=value.Prices;CashAmount=value.CashAmount.Scale(factor);ObservationWeightTotal=value.ObservationWeightTotal;
        Resets=[..value.Resets.Select(r=>new SideResetValue(r.Price,r.CashContribution.Scale(factor)))];
        Applications=[..value.Applications.Select(a=>new SideApplicationValue(a.Application,a.Price,a.CashContribution.Scale(factor)))];
    }
    internal SidePaymentCash Scale(ExactDecimal factor)=>new(this,factor);
}

public abstract record SideSchedule
{
    public Guid SideId { get; }
    public ReferenceKey Currency { get; }
    public Quantity UnitQuantity { get; }
    public string Implementation { get; }
    public abstract ImmutableArray<CurveRequest> Dependencies { get; }
    public abstract IReadOnlyList<ScheduleRow> Rows { get; }
    public abstract SideValuation Evaluate(SideValuationContext context);
    public virtual ImmutableArray<CurveRequest> DependenciesAt(MarketSnapshot snapshot)=>Dependencies;
    protected SideSchedule(Guid sideId,ReferenceKey currency,Quantity unitQuantity,string implementation)
    {SideId=sideId;Currency=currency;UnitQuantity=unitQuantity;Implementation=implementation;}
}

public sealed record SidePaymentSchedule : SideSchedule
{
    public ImmutableArray<ScheduleRow> Payments { get; }
    public override IReadOnlyList<ScheduleRow> Rows=>Payments;
    public override ImmutableArray<CurveRequest> Dependencies => Payments.SelectMany(p => p.Prices)
        .Where(p => p.Lookup is not null||p.ContractObservation is not null||p.Assessment is not null).Select(p => p.Assessment?.Forecast.Market??p.ContractObservation?.Market??p.Lookup!.ProjectionRequest).Distinct().ToImmutableArray();
    public override ImmutableArray<CurveRequest> DependenciesAt(MarketSnapshot snapshot)
    {
        if (snapshot is null || !TradingInstant.IsSupported(snapshot.ValuationAt))
            throw new MarketDataException("side_context", "An explicit supported valuation instant is required.");
        return PriceDependencies(Payments.SelectMany(p=>p.Prices),snapshot);
    }
    internal static ImmutableArray<CurveRequest> PriceDependencies(IEnumerable<SchedulePriceTerm> prices,MarketSnapshot snapshot)=>
        prices.Where(p => p.Lookup is not null||p.ContractObservation is not null||p.Assessment is not null)
            .Select(p => p.Assessment is {} assessment?assessment.ProjectionAt(snapshot):p.ContractObservation is {} observation?observation.ProjectionAt(snapshot):PeriodPriceSelector.ProjectionAt(p.Lookup!, snapshot)).OfType<CurveRequest>().Distinct().ToImmutableArray();
    internal SidePaymentSchedule(ScheduleRow payment)
        : this(payment.SideId, payment.Currency, payment.UnitQuantity, payment.Implementation, [payment]) { }
    internal SidePaymentSchedule(Guid sideId, ReferenceKey currency, Quantity unitQuantity, string implementation,
        ImmutableArray<ScheduleRow> payments) : base(sideId,currency,unitQuantity,implementation)
    {
        if (payments.IsDefaultOrEmpty || payments.Where((p, n) => !p.IsValid || p.Key.SideId != sideId ||
                p.Key.Ordinal != n || p.Currency != currency || p.UnitQuantity != unitQuantity).Any())
            throw new MarketDataException("side_payment_schedule", "Every payment must retain its leg, ordinal, currency and normalized quantity unit.");
        Payments = payments;
    }
    // A due payment needs explicit lifecycle state: it is never priced or discounted.
    public void RequireUndue(MarketSnapshot snapshot)
    {
        if (snapshot is null) throw new MarketDataException("side_context", "An explicit valuation snapshot is required.");
        foreach (var payment in Payments) RequireUndue(payment, snapshot);
    }
    private static void RequireUndue(ScheduleRow payment, MarketSnapshot snapshot)
    {
        if (PaymentDatePolicy.IsOverdue(payment.PaymentAt,snapshot.ValuationAt))
            throw new MarketDataException("side_payment_due", "A due side payment requires explicit lifecycle state before valuation.");
    }
    public override PaymentSideValuation Evaluate(SideValuationContext context)
    {
        if (context is null) throw new MarketDataException("side_context", "A side valuation context is required.");
        if(context.BindingState is CashflowBindingValuation cashState)return EvaluateRemaining(context,cashState.For(this));
        var resolved = Payments.Select(payment =>
        {
            RequireUndue(payment, context.Snapshot);
            return payment.Prices.Select(context.Resolve).ToImmutableArray();
        }).ToImmutableArray();
        var selected=ResolveFactors(context,[..Payments.Select(p=>p.Key)]);
        return new(this, context, Payments.Select((p, n) => new ScheduleRowValue(p, resolved[n], selected[p.Key])).ToImmutableArray());
    }
    private static ImmutableDictionary<SidePaymentKey,SidePaymentFactor> ResolveFactors(SideValuationContext context,ImmutableArray<SidePaymentKey> keys)
    {
        var factors=context.Discounting.Resolve(keys,context.Snapshot);
        if (factors.IsDefault || factors.Length != keys.Length || factors.Any(f => f is null ||
            f.DiscountFactor.CompareTo(default) <= 0 || !Enum.IsDefined(f.Source) || !f.HasValidPaymentDayTerms(context.Snapshot.ValuationAt) ||
            f.Source == DiscountFactorSource.Undiscounted && f.DiscountFactor != ExactDecimal.Parse("1") ||
            !context.Snapshot.HasSameInputs(f.Snapshot)) || factors.Select(f => f.Payment).Distinct().Count() != factors.Length ||
            !factors.Select(f => f.Payment).ToHashSet().SetEquals(keys))
            throw new MarketDataException("side_payment_factors", "Supply one positive factor for each exact side payment and complete context, without missing or extra rows.");
        return factors.ToImmutableDictionary(f=>f.Payment);
    }
    private PaymentSideValuation EvaluateRemaining(SideValuationContext context,PaymentSideState state)
    {
        if(context.Snapshot.Knowledge is null)
            throw new MarketDataException("payment_state","Cash valuation requires an explicit resolved knowledge cutoff.");
        state.Require(this);
        var zero=ExactMoney.Parse("0",Currency);
        var resolved=Payments.Select((payment,n)=>
        {
            var final=state.FinalAt(n,context.Snapshot);
            var cash=final?.Evidence??new SidePaymentCash(payment,payment.Prices.Select(context.Resolve).ToImmutableArray());
            var fixedPrice=cash.Prices.All(p=>p.State!=SchedulePriceState.Projected);
            var due=PaymentDatePolicy.IsOverdue(payment.PaymentAt,context.Snapshot.ValuationAt);
            if(due&&!fixedPrice)throw new MarketDataException("settlement_not_final","Undetermined overdue cash requires established final prices.");
            var paid=state.PaidAt(final,context.Snapshot,cash.CashAmount);var outstanding=cash.CashAmount.Subtract(paid);
            var status=!fixedPrice?CashPaymentState.Projected:cash.CashAmount==zero?CashPaymentState.NoAmountDue:
                outstanding==zero?CashPaymentState.Paid:due?paid==zero?CashPaymentState.Overdue:CashPaymentState.PartPaidOverdue:
                paid==zero?CashPaymentState.FixedUnpaid:CashPaymentState.PartPaid;
            return(Cash:cash,Balance:new CashPaymentBalance(final?.Id,paid,outstanding,status));
        }).ToImmutableArray();
        var keys=resolved.Where(r=>!PaymentDatePolicy.IsDue(r.Cash.Plan.PaymentAt,context.Snapshot.ValuationAt)&&r.Balance.Outstanding!=zero).Select(r=>r.Cash.Plan.Key).ToImmutableArray();
        var factors=ResolveFactors(context,keys);
        var rows=resolved.Select(r=>
        {
            var factor=factors.GetValueOrDefault(r.Cash.Plan.Key);
            var pv=factor is null?r.Balance.Outstanding:r.Balance.Outstanding.Scale(factor.DiscountFactor);
            return new ScheduleRowValue(r.Cash,factor,pv,r.Balance);
        }).ToImmutableArray();
        return new(this,context,rows);
    }
}

public abstract record SideValuation
{
    public const string Policy = "independent_side_rational_pv_v1";
    public virtual string NumericalPolicy => Policy;
    public Guid SideId => Schedule.SideId;
    public ReferenceKey Currency => Schedule.Currency;
    public Quantity UnitQuantity => Schedule.UnitQuantity;
    public SideSchedule Schedule { get; }
    public abstract SideScheduleSnapshot InspectSchedule(string manifest,ExactDecimal scale,OpenEtrm.Shared.Numerics.SignedRatio coefficient,Func<DateOnly,DateTimeOffset> boundary);
    internal SideValuationContext Context { get; }
    public MarketSnapshot Snapshot => Context.Snapshot;
    public ExactMoney PresentValue { get; }
    protected SideValuation(SideSchedule schedule,SideValuationContext context,ExactMoney presentValue)
    {Schedule=schedule;Context=context;PresentValue=presentValue;}
}

public sealed record PaymentSideValuation : SideValuation
{
    public new SidePaymentSchedule Schedule => (SidePaymentSchedule)base.Schedule;
    public ImmutableArray<ScheduleRowValue> Payments { get; }
    public override SideScheduleSnapshot InspectSchedule(string manifest,ExactDecimal scale,OpenEtrm.Shared.Numerics.SignedRatio coefficient,Func<DateOnly,DateTimeOffset> boundary)=>SideScheduleSnapshot.FromRows(this,Payments,manifest,scale,coefficient,boundary);
    internal PaymentSideValuation(SidePaymentSchedule schedule,SideValuationContext context,ImmutableArray<ScheduleRowValue> payments)
        : base(schedule,context,payments.Select(p=>p.RequirePresentValue()).Aggregate((a,b)=>a.Add(b)))
    {Payments=payments;}
}

public sealed record SideContribution
{
    public Guid SideId => Value.SideId;
    public ExactDecimal Coefficient { get; }
    public SideValuation Value { get; }
    public ExactMoney Contribution { get; }
    public OpenEtrm.Shared.Numerics.ExactRatio QuantityRatio { get; }
    internal SideContribution(SideMembership membership, SideValuation value)
    { Coefficient = membership.Coefficient; QuantityRatio=membership.QuantityRatio??OpenEtrm.Shared.Numerics.ExactRatio.One; Value = value; Contribution = value.PresentValue.Scale(QuantityRatio).Scale(Coefficient); }
}

public sealed record InstrumentValuation
{
 public ImmutableArray<SideScheduleSnapshot> InspectSchedules(ImmutableArray<SideScheduleIdentity> schedules,ExactDecimal scale,Func<DateOnly,DateTimeOffset> boundary)
 {
  if(schedules.IsDefault||Sides.Length!=schedules.Length||!Sides.Select(s=>s.SideId).SequenceEqual(schedules.Select(s=>s.SideId)))
   throw new MarketDataException("side_schedule_inspection","Inspect the exact valued instrument's complete Side memberships and retained schedules.");
  return [..Sides.Select((side,slot)=>side.Value.InspectSchedule(schedules[slot].Manifest,scale,
   new SignedRatio(side.QuantityRatio.Numerator,side.QuantityRatio.Denominator)*new SignedRatio(side.Coefficient.ScaledValue,ExactDecimal.WorkingScale),boundary))];
 }

    public const string Policy = "signed_exact_side_pv_sum_v1";
    public Guid InstrumentId { get; }
    public ReferenceKey Currency { get; }
    public Quantity UnitQuantity { get; }
    public MarketSnapshot Snapshot { get; }
    internal SideValuationContext Context { get; }
    public string? ScenarioId => Context.ScenarioId;
    public string CurveNumericalPolicy => Context.CurveNumericalPolicy;
    public ImmutableArray<SideContribution> Sides { get; }
    // A shared swing period left unassessed by another binding's missed deadline also leaves this binding's days of it unassessed (D508).
    public int UnassessedDays => PhysicalLifecycleValue.Unassessed(Sides.SelectMany(side =>
        side.Value is RetainedProgramValuation { Lifecycle: {} lifecycle } ? lifecycle.Rows : [])).Count() +
        (QuantitySwing?.Shared.Sum(s => s.UnassessedDays) ?? 0);
    public bool Incomplete => UnassessedDays != 0;
    public ImmutableArray<ExerciseGroupValue> Groups { get; } = [];
    public SwingQuantityRightValue? QuantitySwing { get; }
    internal ImmutableArray<ExerciseGroupContribution> UnitExerciseGroups { get; } = [];
    internal ExactMoney UndecidedUnitValue { get; }
    public ExactMoney PresentValue { get; }
    public string NumericalPolicy { get; }
    public InstrumentValuation(Instrument instrument,SideValuationContext context,ExactMoney presentValue,string numericalPolicy)
        :this(instrument,context,numericalPolicy)
    {
        if(presentValue is null||presentValue.Currency!=instrument.Currency)
            throw new MarketDataException("instrument_contribution","A unit PV must retain its instrument's exact currency.");
        PresentValue=presentValue;
    }
    private InstrumentValuation(Instrument instrument,SideValuationContext context,string numericalPolicy)
    {
        if(instrument is null||context is null||string.IsNullOrWhiteSpace(numericalPolicy))
            throw new MarketDataException("instrument_context","A unit PV requires an exact instrument, valuation context and numerical policy.");
        InstrumentId=instrument.Id;Currency=instrument.Currency;UnitQuantity=instrument.UnitQuantity;Context=context;Snapshot=context.Snapshot;
        NumericalPolicy=numericalPolicy;Sides=[];PresentValue=null!;UndecidedUnitValue=ExactMoney.Parse("0", Currency);
    }
    internal InstrumentValuation(SidedInstrument instrument, SideValuationContext context, ImmutableArray<SideValuation> values,
        ImmutableArray<ExerciseGroupValue> groups = default, SwingQuantityRightValue? quantitySwing = null)
        :this(instrument,context,(!groups.IsDefaultOrEmpty && groups.Any(group => group.Inputs is not null)
            ? Policy + "/" + RetainedExerciseValuation.ModelPolicy : Policy) +
            (quantitySwing is null ? "" : "/" + quantitySwing.Pricing.NumericalPolicy))
    {
        if (values.IsDefault || values.Length != instrument.Sides.Length || values.Where((v, n) => v is null ||
            v.SideId != instrument.Sides[n].Side.Id || v.Currency != instrument.Currency ||
            v.UnitQuantity != (instrument is CrossCommodityScheduledSwap ? ((FloatingSide)instrument.Sides[n].Side).UnitQuantity : instrument.UnitQuantity)).Any())
            throw new MarketDataException("instrument_contribution", "Every membership requires its own exact side valuation in the instrument currency and unit basis.");
        if (values.Where((v,slot) => !ReferenceEquals(context, v.Context) &&
                !(instrument is IRetainedSideComposition && context.OwnsRetainedOccurrence(v.Context, slot, instrument.Sides[slot].Side)) &&
                !context.OwnsSharedSide(v)).Any())
            throw new MarketDataException("instrument_context", "All side PVs must belong to this valuation operation, including its exact scenario and discount inputs.");
        Sides = values.Select((v, n) => new SideContribution(instrument.Sides[n], v)).ToImmutableArray();
        var sideTotal = Sides.Select(s => s.Contribution).Aggregate((a, b) => a.Add(b));
        Groups = groups.IsDefault ? [] : groups;
        QuantitySwing = quantitySwing;
        if (!Groups.IsEmpty || quantitySwing is not null)
        {
            var held = ((PhysicalCashState)context.BindingState!).Quantity.Amount.ScaledValue;
            var perUnit = new SignedRatio(held.Sign * ExactDecimal.WorkingScale, System.Numerics.BigInteger.Abs(held));
            // Decided obligations are already present in their ordinary membership rows.
            UnitExerciseGroups = [..Groups.Where(g => g.State is "undecided" or "undecided_forecast")
                .Select(g => new ExerciseGroupContribution(new(g.Right, g.From, g.To), g.Counted.Scale(perUnit)))];
            UndecidedUnitValue = UnitExerciseGroups.Aggregate(UndecidedUnitValue, (total, group) => total.Add(group.Value));
            if (quantitySwing?.Counted is {} counted) UndecidedUnitValue = UndecidedUnitValue.Add(counted.Scale(perUnit));
        }
        PresentValue = Groups.IsEmpty && quantitySwing is null ? sideTotal : sideTotal.Add(UndecidedUnitValue);
    }
}
