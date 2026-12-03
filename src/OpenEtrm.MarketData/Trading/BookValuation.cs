using System.Collections.Immutable;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Trading;

public enum ValuationMeasure { PresentValue=1, ExecutionPnl, UnpaidCashPresentValue }

// Operation-owned immutable inputs. A missing discount provider is explicitly
// unavailable, never an instruction to substitute undiscounted cashflows.
public sealed record ValuationSetup(ValuationMeasure Measure,
    ImmutableDictionary<Guid,FuturesMarketBinding> FuturesBindings,ISideDiscounting? Discounting)
{
    // Providers belong to instruments: two instruments can share the same side
    // while selecting different retained discounting terms.
    public IntervalValuationInputs? Interval{get;init;}
    public ImmutableDictionary<Guid,OperatingQuantityInputs> OperatingQuantities{get;init;}=ImmutableDictionary<Guid,OperatingQuantityInputs>.Empty;
    public ImmutableDictionary<Guid,ISideDiscounting> InstrumentDiscounting{get;init;}=ImmutableDictionary<Guid,ISideDiscounting>.Empty;
    public ImmutableDictionary<MeasureBinding,IBindingValuationState> BindingStates{get;init;}=ImmutableDictionary<MeasureBinding,IBindingValuationState>.Empty;
    public ImmutableDictionary<MeasureBinding,BindingAccountingFacts> AccountingFacts{get;init;}=ImmutableDictionary<MeasureBinding,BindingAccountingFacts>.Empty;
    public ImmutableDictionary<Guid,FuturesOptionMarketBinding> OptionBindings{get;init;}=ImmutableDictionary<Guid,FuturesOptionMarketBinding>.Empty;
    public ImmutableDictionary<MeasureBinding,FuturesMarginValueBinding> FuturesValueBindings{get;init;}=ImmutableDictionary<MeasureBinding,FuturesMarginValueBinding>.Empty;
    public ImmutableDictionary<MeasureBinding,FuturesOptionPhysicalValueBinding> PhysicalOptionValueBindings{get;init;}=ImmutableDictionary<MeasureBinding,FuturesOptionPhysicalValueBinding>.Empty;
    public ImmutableDictionary<MeasureBinding,FuturesOptionCashValueBinding> CashOptionValueBindings{get;init;}=ImmutableDictionary<MeasureBinding,FuturesOptionCashValueBinding>.Empty;
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableDictionary<MeasureBinding,ISideDiscounting> BindingDiscounting{get;init;}=ImmutableDictionary<MeasureBinding,ISideDiscounting>.Empty;
    // A lifecycle component keeps one held consumer from a source portfolio;
    // unrelated instruments and bindings cannot travel into its ordinary PV.
    internal ValuationSetup ForPositions(ImmutableArray<RiskPosition> positions)
    {
        if(positions.IsDefaultOrEmpty||positions.Any(p=>p is null))throw new MarketDataException("valuation_context","Select the exact nonempty held position subset.");
        return ForInputs(positions.Select(p=>p.ValuationId).ToHashSet(),positions.Select(p=>new MeasureBinding(p.Owner,p.BindingId)).ToHashSet());
    }
    internal ValuationSetup ForPosition(AccountingPositionKey position,Guid instrument)
    {
        if(!position.IsValid||instrument==Guid.Empty)throw new MarketDataException("valuation_context","Retain the exact held position and instrument.");
        return ForInputs([instrument],[new(position.Owner,position.BindingId)]);
    }
    private ValuationSetup ForInputs(HashSet<Guid> instruments,HashSet<MeasureBinding> bindings)
    {
        if(FuturesBindings is null||InstrumentDiscounting is null||OperatingQuantities is null||OptionBindings is null||BindingStates is null||AccountingFacts is null||FuturesValueBindings is null||PhysicalOptionValueBindings is null||CashOptionValueBindings is null||BindingDiscounting is null)
            throw new MarketDataException("valuation_context","Retain complete explicit valuation inputs.");
        return this with{FuturesBindings=FuturesBindings.Where(p=>instruments.Contains(p.Key)).ToImmutableDictionary(),
            InstrumentDiscounting=InstrumentDiscounting.Where(p=>instruments.Contains(p.Key)).ToImmutableDictionary(),
            OperatingQuantities=OperatingQuantities.Where(p=>instruments.Contains(p.Key)).ToImmutableDictionary(),
            OptionBindings=OptionBindings.Where(p=>instruments.Contains(p.Key)).ToImmutableDictionary(),
            FuturesValueBindings=FuturesValueBindings.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary(),
            PhysicalOptionValueBindings=PhysicalOptionValueBindings.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary(),
            CashOptionValueBindings=CashOptionValueBindings.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary(),
            BindingDiscounting=BindingDiscounting.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary(),
            BindingStates=BindingStates.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary(),
            AccountingFacts=AccountingFacts.Where(p=>bindings.Contains(p.Key)).ToImmutableDictionary()};
    }
}

// Operation/scenario-local reuse. Reference identity of the resolved discount
// provider is intentional; equal-looking providers do not establish equal pins.
internal sealed class SideValuationContexts
{
    private sealed record Key(ISideDiscounting? Provider,UnitPricingContract Declaration,IBindingValuationState? State,OperatingQuantityInputs? Operating,RetainedProgramContext? Retained);
    private sealed class Keys:IEqualityComparer<Key>
    {
        public bool Equals(Key? a,Key? b)=>ReferenceEquals(a,b)||a is not null&&b is not null&&ReferenceEquals(a.Provider,b.Provider)&&ReferenceEquals(a.State,b.State)&&ReferenceEquals(a.Operating,b.Operating)&&ReferenceEquals(a.Retained,b.Retained)&&a.Declaration.SameInputFence(b.Declaration);
        public int GetHashCode(Key key)
        {
            var hash=key.Provider is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Provider);
            return HashCode.Combine(hash,key.Declaration.InputFenceHash(),key.State is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.State),
                key.Operating is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Operating),
                key.Retained is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Retained));
        }
    }
    private sealed record SharedKey(Guid SideId,DefinitionIdentity Economics,DefinitionIdentity? PricingBinding,string? RetainedManifest,
        ISideDiscounting? Provider,DateTimeOffset CalculationAt,bool IsLifecycleProjection,ValuationMeasure Measure,
        ContractObservationPricing? ObservationPricing,OpenEtrm.MarketData.Calculation.ConnectedScenario? ObservationScenario);
    private sealed class SharedKeys:IEqualityComparer<SharedKey>
    {
        public bool Equals(SharedKey? a,SharedKey? b)=>ReferenceEquals(a,b)||a is not null&&b is not null&&
            a.SideId==b.SideId&&a.Economics==b.Economics&&a.PricingBinding==b.PricingBinding&&a.RetainedManifest==b.RetainedManifest&&
            ReferenceEquals(a.Provider,b.Provider)&&a.CalculationAt==b.CalculationAt&&a.IsLifecycleProjection==b.IsLifecycleProjection&&
            a.Measure==b.Measure&&ReferenceEquals(a.ObservationPricing,b.ObservationPricing)&&ReferenceEquals(a.ObservationScenario,b.ObservationScenario);
        public int GetHashCode(SharedKey key)
        {
            var h=new HashCode();
            h.Add(key.SideId);h.Add(key.Economics);h.Add(key.PricingBinding);h.Add(key.RetainedManifest,StringComparer.Ordinal);
            h.Add(key.Provider is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Provider));
            h.Add(key.CalculationAt);h.Add(key.IsLifecycleProjection);h.Add(key.Measure);
            h.Add(key.ObservationPricing is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.ObservationPricing));
            h.Add(key.ObservationScenario is null?0:System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.ObservationScenario));
            return h.ToHashCode();
        }
    }
    private sealed record SharedEntry(SideValuation Value,ImmutableArray<CurveRequest> PriceDependencies,
        ImmutableArray<VolatilityInput> VolatilityDependencies,ImmutableArray<DiscountInput> DiscountInputs,ValuationTimeDependency TimeDependency);
    private readonly Dictionary<Key,SideValuationContext> contexts=new(new Keys());
    private readonly Dictionary<SharedKey,SharedEntry> sharedSides=new(new SharedKeys());
    internal int Calculations=>contexts.Values.Sum(c=>c.EvaluatedSides);
    internal SideValuationContext Get(ISideDiscounting? provider,UnitPricingContract declaration,IBindingValuationState? state,OperatingQuantityInputs? operating,RetainedProgramContext? retained,Func<SideValuationContext> create)
    {
        var key=new Key(provider,declaration,state,operating,retained);
        if(!contexts.TryGetValue(key,out var context)){context=create();contexts.Add(key,context);}
        return context;
    }
    internal bool TryGetShared(SideValuationContext caller,Side side,DefinitionIdentity economics,UnitPricingContract declaration,out SideValuation value)
    {
        var key=MakeKey(caller,side,economics);
        if(sharedSides.TryGetValue(key,out var entry)&&
            caller.Snapshot.HasSameInputs(entry.Value.Context.Snapshot)&&
            caller.ScenarioId==entry.Value.Context.ScenarioId&&
            caller.CurveNumericalPolicy==entry.Value.Context.CurveNumericalPolicy&&
            caller.ArePermitted(entry.PriceDependencies)&&
            entry.TimeDependency==declaration.Time&&
            (entry.VolatilityDependencies.IsEmpty||entry.VolatilityDependencies.All(v=>declaration.Volatility.Contains(v)))&&
            (entry.DiscountInputs.IsEmpty||entry.DiscountInputs.All(d=>declaration.DiscountInputs.Any(o=>o.Payment==d.Payment&&ReferenceEquals(o.Provider,d.Provider)&&d.SameSource(o)))))
        {
            value=entry.Value;
            return true;
        }
        value=null!;
        return false;
    }
    internal void RecordShared(SideValuationContext caller,Side side,DefinitionIdentity economics,UnitPricingContract declaration,SideValuation value)
    {
        var key=MakeKey(caller,side,economics);
        var vol=side is FixedSide or FloatingSide?ImmutableArray<VolatilityInput>.Empty:declaration.Volatility;
        var discounts=side is FixedSide or FloatingSide?ImmutableArray<DiscountInput>.Empty:declaration.DiscountInputs;
        sharedSides.TryAdd(key,new(value,side.DependenciesAt(caller.Snapshot),vol,discounts,declaration.Time));
    }
    private static SharedKey MakeKey(SideValuationContext caller,Side side,DefinitionIdentity economics)=>
        new(side.Id,economics,side.PricingBindingIdentity,side.RetainedSchedule?.Manifest,
            caller.DiscountingOrNull,caller.UnitEvaluation.CalculationAt,caller.UnitEvaluation.IsLifecycleProjection,
            caller.UnitEvaluation.Measure,caller.ObservationPricing,caller.ObservationScenario);
}

public sealed class UnitValuationContext
{
    internal CurveBuild? Market=>pricing?.Authority;
    internal (CurveBuild Basis, CurveBuild Scenario) RetainedProgramMarkets(ImmutableArray<CurveRequest> dependencies)
    {
        if (pricing?.NativeProgramBasis is not {} basis || pricing.NativeIntervalScenario is not {} scenario ||
            declaration is null || dependencies.Any(d => !declaration.Dependencies.Contains(d)))
            throw new MarketDataException("native_program_context", "Retained programs require their declared inputs in the shared base and scenario market.");
        return (basis, scenario);
    }
    internal ValuationSetup Setup {get;}
    internal MarketSnapshot Snapshot {get;}
    // The source certificate and the hypothetical calculation clock are distinct.
    public DateTimeOffset CalculationAt=>pricing?.CalculationAt??declarationAt??Snapshot.ValuationAt;
    public bool IsLifecycleProjection=>pricing?.IsLifecycleProjection??declarationAt is not null;
    private readonly DateTimeOffset? declarationAt;
    private readonly PreparedValuationEnvironment? pricing;
    private readonly UnitPricingContract? declaration;
    private readonly CancellationToken cancellation;
    internal CancellationToken Cancellation=>cancellation;
    // A unit valuation inside a prepared market, as risk and portfolio reads run it; the direct read route has none.
    internal bool Priced=>pricing is not null&&declaration is not null;
    private readonly SideValuationContexts sideContexts;
    public IBindingValuationState? BindingState{get;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public MeasureBinding? PricingBinding{get;}
    internal int SideCalculations=>sideContexts.Calculations;
    public PricingInputs Inputs=>declaration is {} contract&&pricing is {} market?new(market,contract,cancellation):
        throw new MarketDataException("risk_dependency","A unit valuation requires its declared market inputs.");
    public ValuationMeasure Measure=>Setup.Measure;
    public DeliveryCoverage? Coverage{get;}
    internal ValueMeasureSet? Measures{get;private set;}
    // Named parts of this unit value, recorded by the instrument while valuing it; the portfolio checks they sum to it.
    internal ImmutableArray<ValueComponent> Components{get;private set;}=[];
    internal void RecordComponents(ImmutableArray<ValueComponent> components)
    {
        if(!Components.IsEmpty||declaration is null||components.IsDefaultOrEmpty||components.Any(c=>c is null||c.Value.Currency!=declaration.Currency)||
            components.Select(c=>c.Name).Distinct().Count()!=components.Length)
            throw new MarketDataException("valuation_components","Value components require one exact declared unit valuation and distinct names.");
        Components=components;
    }
    // An independent partition by signed Instrument membership, from the same evaluation.
    internal ImmutableArray<InstrumentEntryValue> Entries{get;private set;}=[];
    internal ImmutableArray<ExerciseGroupContribution> ExerciseGroups { get; private set; } = [];
    internal ImmutableArray<ExerciseGroupValue> HeldGroupValues { get; private set; } = [];
    internal SwingQuantityRightValue? HeldQuantitySwing { get; private set; }
    public int UnassessedDays { get; private set; }
    internal void RecordEntries(InstrumentValuation value)
    {
        if(!Entries.IsEmpty || value is null || declaration is not null && value.InstrumentId != declaration.Id)
            throw new MarketDataException("valuation_entries","Retain one entry partition from this exact unit Instrument valuation.");
        UnassessedDays = value.UnassessedDays;
        HeldQuantitySwing = value.QuantitySwing;
        HeldGroupValues = value.Groups;
        ExerciseGroups = value.UnitExerciseGroups;
        // A shared swing period left unassessed by another binding names this binding's days of it on its swing source (D508).
        var shared=value.QuantitySwing?.SharedMissing??[];
        Entries=[..value.Sides.Select((side,slot)=>new InstrumentEntryValue(slot,side.Contribution)
            {UnassessedDays=(side.Value is RetainedProgramValuation {Lifecycle: {} lifecycle}?lifecycle.UnassessedDays:0)+shared.Count(d=>d.SourceSlot==slot),
             MissingAssessments=[..side.Value is RetainedProgramValuation {Lifecycle: {} assessed}?assessed.MissingAssessments:[],..shared.Where(d=>d.SourceSlot==slot)]})];
    }
    internal void RecordMeasures(ValueMeasureSet measures)
    {
        if(Measures is not null || declaration is null || measures.Currency!=declaration.Currency)
            throw new MarketDataException("valuation_measures","Companion measures require one exact declared unit valuation.");
        Measures=measures;
    }
    public IntervalValuationSession? IntervalSession{get;}
    private ISideDiscounting? BindingDiscounting=>BindingState is {} state?Setup.BindingDiscounting.GetValueOrDefault(new(state.Owner,state.BindingId)):null;
    public ISideDiscounting PaymentDiscounting(Guid instrument)=>BindingDiscounting??Setup.Discounting??Setup.InstrumentDiscounting.GetValueOrDefault(instrument)??
        throw new MarketDataException("side_context","Supply this instrument's explicit payment discount inputs.");
    public ISideDiscounting DiscountProvider=>BindingDiscounting??Setup.Discounting??(declaration is {} selected?PaymentDiscounting(selected.Id):
        throw new MarketDataException("side_context","Select this instrument before reading its payment discount inputs."));
    internal FuturesMarginValueBinding? FuturesValue()=>BindingState is {} state?
        Setup.FuturesValueBindings.GetValueOrDefault(new(state.Owner,state.BindingId)):null;
    internal FuturesOptionPhysicalValueBinding? PhysicalOptionValue()=>PricingBinding is {} binding?
        Setup.PhysicalOptionValueBindings.GetValueOrDefault(binding):null;
    internal FuturesOptionCashValueBinding? CashOptionValue()=>PricingBinding is {} binding?
        Setup.CashOptionValueBindings.GetValueOrDefault(binding):null;
    internal UnitValuationContext(MarketSnapshot snapshot,ValuationSetup setup,PreparedValuationEnvironment? market=null,UnitPricingContract? declaration=null,CancellationToken cancellation=default,DeliveryCoverage? coverage=null,IntervalValuationSession? intervalSession=null,
        SideValuationContexts? sideContexts=null,IBindingValuationState? bindingState=null,DateTimeOffset? calculationAt=null,MeasureBinding? pricingBinding=null)
    {
        if(market is not null&&declaration is null&&(setup.Discounting??setup.InstrumentDiscounting.Values.FirstOrDefault()) is {} provider)
            SideValuationContext.Validate(snapshot,provider);
        Snapshot=snapshot;Setup=setup;Coverage=coverage;IntervalSession=intervalSession;pricing=market;this.declaration=declaration;this.cancellation=cancellation;
        this.sideContexts=sideContexts??new();BindingState=bindingState;declarationAt=calculationAt;PricingBinding=pricingBinding;
    }
    internal UnitValuationContext For(UnitPricingContract contract,DeliveryCoverage? coverage=null,IBindingValuationState? bindingState=null,MeasureBinding? pricingBinding=null)=>new(Snapshot,Setup,pricing,contract,cancellation,coverage,IntervalSession,sideContexts,bindingState,declarationAt,pricingBinding);
    internal UnitValuationContext ForCoverage(DeliveryCoverage? coverage,IBindingValuationState? state=null,MeasureBinding? pricingBinding=null)=>new(Snapshot,Setup,pricing,declaration,cancellation,coverage,IntervalSession,bindingState:state,calculationAt:declarationAt,pricingBinding:pricingBinding);
    public ImmutableArray<QuoteFactor> ResolveFactors(ImmutableArray<CurveRequest> dependencies)
    {
        if(declaration is null||pricing is null||dependencies.IsDefault||dependencies.Any(d=>!declaration.Dependencies.Contains(d)))
            throw new MarketDataException("risk_dependency","Factor resolution requires this instrument's exact declared inputs.");
        return pricing.Factors(dependencies,cancellation);
    }
    internal FuturesMarketBinding Futures(Guid instrument)
    {
        if(!Setup.FuturesBindings.TryGetValue(instrument,out var binding)||binding.Instrument.Id!=instrument)
            throw new MarketDataException("valuation_binding","An exact futures pricing binding is required for this instrument.");
        if(pricing is not null&&pricing.Authority is null)
            throw new MarketDataException("valuation_binding","Futures pricing requires its exact qualified market definition authority.");
        return binding;
    }
    internal FuturesOptionMarketBinding FuturesOption(Guid instrument)
    {
        if(Setup.OptionBindings is null||!Setup.OptionBindings.TryGetValue(instrument,out var binding)||binding.Instrument.Id!=instrument)
            throw new MarketDataException("valuation_binding","An exact futures-option pricing binding is required for this instrument.");
        if(pricing is not null&&pricing.Authority is null)
            throw new MarketDataException("valuation_binding","Futures-option pricing requires its exact qualified market definition authority.");
        return binding;
    }
    internal SideValuationContext SideContext(ISideDiscounting? selected=null)=>SideContextCore(selected,BindingState);
    internal SideValuationContext SideContextWithoutBindingState()=>SideContextCore(null,null);
    internal SideValuationContext SideContextRetained(RetainedProgramContext retained)=>SideContextCore(null,BindingState,retained);
    private SideValuationContext SideContextCore(ISideDiscounting? selected,IBindingValuationState? state,RetainedProgramContext? retained=null)
    {
        if(pricing is null||declaration is null)
            throw new MarketDataException("side_context","Supply the declared market and explicit payment discount inputs.");
        var provider=selected??Setup.Discounting??Setup.InstrumentDiscounting.GetValueOrDefault(declaration.Id);
        var operating=Setup.OperatingQuantities.GetValueOrDefault(declaration.Id);
        return sideContexts.Get(provider,declaration,state,operating,retained,()=>
        {
            var context=pricing.Context(provider,declaration.Dependencies,cancellation,Inputs).WithBindingState(state)
                .WithUnitEvaluation(CalculationAt,IsLifecycleProjection,Measure,cancellation);
            if(retained is not null) context = context.WithRetainedPrograms(retained);
            if(operating is not null) return context.WithOperatingQuantities(operating);
            return state is null&&retained is null&&Setup.Interval is null?context.WithSharedSides(sideContexts,declaration):context;
        });
    }
}

public sealed record BookRiskFactors(Guid BookId,ImmutableArray<QuoteFactor> Factors);

public sealed record BookCurrencyValue(Guid BookId,ReferenceKey Currency,ExactMoney Value)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;
}
public sealed record ValueComponent(string Name,ExactMoney Value);
public sealed record InstrumentEntryValue(int Slot,ExactMoney Value)
{
    public ImmutableArray<MissingDayAssessment> MissingAssessments { get; init; } = [];
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;
}
[method:System.Text.Json.Serialization.JsonConstructor]
public sealed record MeasureBinding(Guid TradeId,Guid BindingId)
{
    public AccountingOwnerKey Owner{get;init;}=new(AccountingOwnerKind.Trade,TradeId);
    public MeasureBinding(AccountingOwnerKey owner,Guid bindingId):this(owner.TradeId,bindingId){Owner=owner;}
}
public sealed record BookValueMeasures(Guid BookId,ReferenceKey Currency,ValueMeasureSet Measures,
    ImmutableArray<MeasureBinding> Bindings);
public sealed class PortfolioValue
{
    public ImmutableArray<ExactMoney> Positions{get;}
    public ImmutableArray<BookCurrencyValue> Totals{get;}
    public ImmutableArray<ExactMoney> UnitValues{get;}
    // Companion measures retain the base context even when this result is a shocked PV.
    public ImmutableArray<BookValueMeasures> BaseMeasures{get;}
    // Per unit and per position (holdings detail), the named components of each value; empty where an instrument has none.
    internal ImmutableArray<ImmutableArray<ValueComponent>> UnitComponents{get;init;}=[];
    internal ImmutableArray<ImmutableArray<ValueComponent>> PositionComponents{get;init;}=[];
    internal ImmutableArray<ImmutableArray<InstrumentEntryValue>> UnitEntries{get;init;}=[];
    internal ImmutableArray<ImmutableArray<InstrumentEntryValue>> PositionEntries{get;init;}=[];
    // Held reports already include the signed binding quantity. Preserve them with their pricing scope for scenario reuse.
    internal ImmutableArray<SwingQuantityRightValue?> PositionQuantitySwings { get; init; } = [];
    internal ImmutableArray<SwingQuantityRightValue?> ScopeQuantitySwings { get; init; } = [];
    internal ImmutableArray<ImmutableArray<ExerciseGroupValue>> ScopeGroupValues { get; init; } = [];
    internal ImmutableArray<ImmutableArray<ExerciseGroupValue>> PositionGroupValues { get; init; } = [];
    internal ImmutableArray<ImmutableArray<ExerciseGroupContribution>> UnitExerciseGroups { get; init; } = [];
    internal ImmutableArray<ImmutableArray<ExerciseGroupContribution>> PositionExerciseGroups { get; init; } = [];
    internal ImmutableArray<int> UnitUnassessedDays {get;init;}=[];
    internal ImmutableArray<int> PositionUnassessedDays {get;init;}=[];
    public ImmutableArray<MissingDayAssessment> MissingAssessments(int position) => PositionUnassessedDays[position] == 0 ? [] :
        [..PositionEntries[position].SelectMany(entry => entry.MissingAssessments).Distinct()];
    public int UnassessedDays => PositionUnassessedDays.Sum();
    public bool Incomplete => UnassessedDays != 0;
    public int UnitValuations{get;}
    public int QuantityApplications{get;}
    public int SideCalculations{get;}
    public IntervalValuationSession? IntervalSession{get;}
    internal ValuationPortfolio Owner{get;}
    internal PreparedValuationEnvironment Market{get;}
    internal ImmutableArray<UnitPricingContract> Declarations{get;}
    internal PortfolioValue(ValuationPortfolio owner,PreparedValuationEnvironment market,ImmutableArray<UnitPricingContract> declarations,
        ImmutableArray<ExactMoney> positions,ImmutableArray<BookCurrencyValue> totals,ImmutableArray<ExactMoney> units,int calls,int quantityApplications,IntervalValuationSession? intervalSession,ImmutableArray<BookValueMeasures> baseMeasures,int sideCalculations)
    {Owner=owner;Market=market;Declarations=declarations;Positions=positions;Totals=totals;UnitValues=units;UnitValuations=calls;QuantityApplications=quantityApplications;IntervalSession=intervalSession;BaseMeasures=baseMeasures;SideCalculations=sideCalculations;}
}

// This is a resolved, authorized valuation projection of the stored trade ->
// instrument/quantity bindings. It creates no alternative persisted trade model.
public sealed class Book
{
    public Guid Id{get;}
    private readonly ImmutableArray<(int Position,int Unit)> bindings;
    private sealed record NetHolding(int Unit,ExactQuantity Quantity,ExactMoney Basis);
    private readonly ImmutableArray<NetHolding> net;
    internal Book(Guid id,ImmutableArray<(int Position,int Unit)> bindings,ImmutableArray<RiskPosition> positions)
    {
        Id=id;this.bindings=bindings;
        net=bindings.GroupBy(b=>b.Unit).Select(group=>
        {
            var rows=group.Select(b=>positions[b.Position]).ToArray();
            var quantity=rows.Select(p=>ExactQuantity.FromQuantity(p.Quantity)).Aggregate((a,b)=>a.Add(b));
            var basis=ExactMoney.FromMoney(new(default,rows[0].FixedBasis.Currency));
            foreach(var p in rows)
            {
                if(p.UnitBasis.Money.Numerator!="0")basis=basis.Add(p.UnitBasis.Money.Scale(p.Quantity.Amount));
                if(p.FixedBasis.Amount!=default)basis=basis.Add(ExactMoney.FromMoney(p.FixedBasis));
            }
            return new NetHolding(group.Key,quantity,basis);
        }).ToImmutableArray();
    }
    internal int PV(ImmutableArray<RiskPosition> positions,ImmutableArray<ExactMoney> units,
        PortfolioValue? prior,ExactMoney[] results,Dictionary<(Guid,ReferenceKey),ExactMoney> totals,CancellationToken ct)
    {
        var applications=0;
        if(results.Length==0)
        {
            foreach(var holding in net)
            {
                ct.ThrowIfCancellationRequested();var unit=units[holding.Unit];var key=(Id,unit.Currency);
                if(prior is not null&&ReferenceEquals(unit,prior.UnitValues[holding.Unit]))continue;
                var cash=prior is null?unit:unit.Subtract(prior.UnitValues[holding.Unit]);
                var change=cash.Scale(holding.Quantity,holding.Quantity.Specification);
                if(prior is null)change=change.Subtract(holding.Basis);
                totals[key]=totals.TryGetValue(key,out var total)?total.Add(change):change;applications++;
            }
            return applications;
        }
        foreach(var (index,unit) in bindings)
        {
            ct.ThrowIfCancellationRequested();
            var p=positions[index];var key=(Id,p.FixedBasis.Currency);
            if(prior is not null&&ReferenceEquals(units[unit],prior.UnitValues[unit]))
            {results[index]=prior.Positions[index];continue;}
            var value=units[unit].Subtract(p.UnitBasis.Money).Scale(p.Quantity.Amount).Subtract(ExactMoney.FromMoney(p.FixedBasis));
            results[index]=value;applications++;
            var change=prior is null?value:value.Subtract(prior.Positions[index]);
            totals[key]=totals.TryGetValue(key,out var total)?total.Add(change):change;
        }
        return applications;
    }
}

public sealed record UnitValuationScope(Instrument Instrument,DeliveryCoverage? Coverage,MeasureBinding? BindingState=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]MeasureBinding? PricingBinding=null);

public sealed class ValuationPortfolio
{
    // Definitions may be reused across independently labelled valuation groups.
    // Reuse never merges holding state, quantities, discounting or measures.
    public static ImmutableArray<Instrument> DistinctInstruments(ImmutableArray<ValuationPortfolio> portfolios)
    {
        if(portfolios.IsDefaultOrEmpty||portfolios.Any(p=>p is null))
            throw Error("risk_contract","Select explicit nonempty valuation groups.");
        var instruments=new Dictionary<Guid,Instrument>();
        foreach(var instrument in portfolios.SelectMany(p=>p.Instruments))
        {
            if(instruments.TryGetValue(instrument.Id,out var prior))prior.RequireSameDefinition(instrument);
            else instruments.Add(instrument.Id,instrument);
        }
        if(portfolios.SelectMany(p=>p.Positions).Where(p=>instruments[p.ValuationId].SupportsWholePosition)
            .GroupBy(p=>p.ValuationId).Any(g=>g.Count()!=1))
            throw Error("risk_whole_position","One whole-contract identity may occur only once in a complete valuation scope.");
        return [..instruments.Values.OrderBy(i=>i.Id)];
    }
    public static ValuationPortfolio FromTrades(ImmutableArray<Trade> trades,ValuationSetup setup)
    {
        if(setup is null)throw Error("valuation_measure","Select an explicit valuation measure and its inputs.");
        if(trades.IsDefaultOrEmpty||trades.Any(t=>t is null)||trades.Select(t=>t.Id).Distinct().Count()!=trades.Length)
            throw Error("trade_definition","Select distinct explicit trades for valuation.");
        var instruments=new Dictionary<Guid,Instrument>();
        var positions=ImmutableArray.CreateBuilder<RiskPosition>();
        foreach(var trade in trades)foreach(var binding in trade.Instruments)
        {
            var instrument=binding.Instrument;
            if(instruments.TryGetValue(instrument.Id,out var prior)&&!ReferenceEquals(prior,instrument))prior.RequireSameDefinition(instrument);
            instruments.TryAdd(instrument.Id,instrument);
            if(setup.Measure==ValuationMeasure.ExecutionPnl&&binding.Execution is null)
                throw Error("valuation_measure","Execution P&L requires explicit execution facts for every trade binding.");
            var basis=setup.Measure==ValuationMeasure.ExecutionPnl?binding.Execution!.Basis(instrument):
                new UnitMoney(new Money(default,instrument.Currency),binding.Quantity.Specification);
            positions.Add(new(trade.Id,binding.Id,trade.BookId,instrument.Id,binding.Quantity,basis,new Money(default,instrument.Currency)){Coverage=binding.Coverage});
        }
        return new([..instruments.Values],positions.ToImmutable(),setup);
    }
    public ImmutableArray<Instrument> Instruments{get;}
    public ImmutableArray<UnitValuationScope> Scopes{get;}
    public ImmutableArray<RiskPosition> Positions{get;}
    public ImmutableArray<Book> Books{get;}
    public ValuationSetup Setup{get;}
    private readonly Dictionary<Guid,int> indexes;
    private readonly Dictionary<(Guid,DeliveryCoverage?,MeasureBinding?,MeasureBinding?),int> scopeIndexes;
    private readonly Dictionary<MeasureBinding,MeasureBinding> sharedCashBindings;
    public ValuationPortfolio(ImmutableArray<Instrument> instruments,ImmutableArray<RiskPosition> positions,ValuationSetup setup)
    {
        Setup=setup??throw Error("valuation_measure","Choose an explicit valuation measure and its resolved inputs.");
        if(!Enum.IsDefined(Setup.Measure)||Setup.FuturesBindings is null||instruments.IsDefaultOrEmpty||positions.IsDefaultOrEmpty||
            instruments.Length>100000||positions.Length>100000||instruments.Any(i=>i is null)||positions.Any(p=>p is null)||
            instruments.Select(i=>i.Id).Distinct().Count()!=instruments.Length)
            throw Error("risk_contract","Use a bounded nonempty portfolio with unique unit instrument identities and an explicit valuation measure.");
        Instruments=instruments.OrderBy(i=>i.Id).ToImmutableArray();
        Positions=positions.OrderBy(p=>p.Owner.Kind).ThenBy(p=>p.Owner.Id).ThenBy(p=>p.BindingId).ToImmutableArray();
        indexes=Instruments.Select((i,n)=>(i.Id,n)).ToDictionary(p=>p.Id,p=>p.n);
        if(Setup.OperatingQuantities is null||Setup.OperatingQuantities.Any(p=>!indexes.ContainsKey(p.Key)||p.Value is null))
            throw Error("operating_context","Operating quantity inputs must belong to an exact held instrument.");
        foreach(var(id,inputs)in Setup.OperatingQuantities)
        {
            if(Instruments[indexes[id]] is not OperatingRightInstrument operating||
                inputs.Cells.Select(c=>c.Port).Concat(inputs.ScenarioCells.Select(c=>c.Port)).Any(p=>p.Resource!=operating.Resource))
                throw Error("operating_context","An operating input set must retain the held right's exact resource.");
        }
        if(Setup.InstrumentDiscounting is null||Setup.Discounting is not null&&!Setup.InstrumentDiscounting.IsEmpty||
            Setup.InstrumentDiscounting.Any(p=>!indexes.ContainsKey(p.Key)||p.Value is null))
            throw Error("side_context","Select one explicit shared discount provider or exact held-instrument providers.");
        if(Positions.Select(p=>(p.Owner,p.BindingId)).Distinct().Count()!=Positions.Length||
            Positions.GroupBy(p=>p.Owner).Any(g=>g.Select(p=>p.BookId).Distinct().Count()!=1))
            throw Error("risk_position","Held bindings must be distinct and one owner must have one book.");
        if(Positions.GroupBy(p=>p.ValuationId).Any(g=>g.Count()>1&&indexes.TryGetValue(g.Key,out var index)&&
            !Instruments[index].SupportsQuantityScaling&&Instruments[index].SupportsFixedUnitBinding))
            throw Error("risk_fixed_unit_binding","A fixed-unit instrument has one exact held binding; independently deliverable rights require separate instrument identities.");
        foreach(var p in Positions)
        {
            if(!p.Owner.Matches(p.TradeId)||p.BindingId==Guid.Empty||p.BookId==Guid.Empty||!indexes.TryGetValue(p.ValuationId,out var index))
                throw Error("risk_position","Each holding requires an exact owner, binding, book and unit instrument.");
            var instrument=Instruments[index];
            instrument.RequireHolding(p.Quantity,p.Coverage);
            if(instrument.SupportsWholePosition&&Setup.Measure!=ValuationMeasure.PresentValue)
                throw Error("valuation_measure","A whole-contract position supports present value only, without an execution or cash-only reinterpretation.");
            if(p.Quantity.Specification!=instrument.UnitQuantity.Specification||p.UnitBasis.Quantity!=p.Quantity.Specification||
                p.FixedBasis.Currency!=instrument.Currency||p.UnitBasis.Money.Currency!=instrument.Currency)
                throw Error("risk_position","Each external holding requires the instrument's exact quantity basis and currency.");
            if(Setup.Measure!=ValuationMeasure.ExecutionPnl&&
                (p.FixedBasis.Amount!=default||p.UnitBasis.Money.Numerator!="0"))
                throw Error("valuation_measure","Execution bases require the explicitly selected execution-P&L operation.");
        }
        if(Positions.Where(p=>Instruments[indexes[p.ValuationId]].SupportsWholePosition).GroupBy(p=>p.ValuationId).Any(g=>g.Count()!=1))
            throw Error("risk_whole_position","One whole-contract identity may occur only once in this portfolio.");
        // This projection cannot infer an intended termination or coverage envelope.
        // It can still refuse double-counted delivery across retained/amended bindings.
        foreach(var trade in Positions.Where(p=>p.Coverage is not null).GroupBy(p=>p.Owner))
        {
            var coverage=trade.Select(p=>p.Coverage!).OrderBy(c=>c.From).ToArray();
            if(coverage.Zip(coverage.Skip(1)).Any(pair=>pair.First.To>pair.Second.From))
                throw Error("ppa_segment_coverage","A trade's PPA bindings cannot overlap, including across an amended instrument identity.");
        }
        if(Positions.Select(p=>p.ValuationId).Distinct().Count()!=Instruments.Length)
            throw Error("risk_contract","Every unit instrument must have a held consumer.");
        if(Setup.BindingStates is null||Setup.FuturesValueBindings is null||Setup.PhysicalOptionValueBindings is null||Setup.CashOptionValueBindings is null)throw Error("settlement_scope","Supply explicit binding valuation inputs.");
        var held=Positions.ToDictionary(p=>new MeasureBinding(p.Owner,p.BindingId));
        if(Setup.BindingDiscounting is null)throw Error("payment_discount_scope","Retain explicit held cash carrying inputs.");
        foreach(var(binding,provider)in Setup.BindingDiscounting)
            if(provider is null||Setup.Measure!=ValuationMeasure.PresentValue||!held.TryGetValue(binding,out var position)||
                Instruments[indexes[position.ValuationId]] is not CashPaymentInstrument||!Setup.BindingStates.ContainsKey(binding)||
                provider is IProjectionCurrencyCurve curve&&curve.Currency!=Instruments[indexes[position.ValuationId]].Currency)
                throw Error("payment_discount_scope","Selected cash carrying belongs to an exact held payment, native binding state and matching currency.");
        foreach(var(binding,value)in Setup.FuturesValueBindings)
            if(Setup.Measure!=ValuationMeasure.PresentValue||value is null||!held.TryGetValue(binding,out var position)||Instruments[indexes[position.ValuationId]] is not FuturesContract||
                !Setup.BindingStates.ContainsKey(binding))throw Error("futures_margin_value","Pending-VM inputs must belong to the exact held future with retained valuation state.");
        foreach(var(binding,value)in Setup.PhysicalOptionValueBindings)
            if(Setup.Measure!=ValuationMeasure.PresentValue||value is null||!held.TryGetValue(binding,out var position)||
                Instruments[indexes[position.ValuationId]] is not FuturesOptionInstrument||!Setup.OptionBindings.ContainsKey(position.ValuationId))
                throw Error("physical_option_binding","Physical option pricing inputs must belong to an exact held option with its retained reference calibration.");
        foreach(var(binding,value)in Setup.CashOptionValueBindings)
            if(Setup.Measure!=ValuationMeasure.PresentValue||value is null||!held.TryGetValue(binding,out var position)||
                Instruments[indexes[position.ValuationId]] is not FuturesOptionInstrument||!Setup.OptionBindings.ContainsKey(position.ValuationId)||
                Setup.PhysicalOptionValueBindings.ContainsKey(binding))
                throw Error("cash_option_binding","Cash option pricing inputs must belong to one exact held option and retained reference calibration, with a single selected strategy.");
        foreach(var (binding,state) in Setup.BindingStates)
        {
            if(state is null||!held.TryGetValue(binding,out var position)||position.Quantity!=state.Quantity||
                !binding.Owner.Matches(binding.TradeId)||!state.Owner.Matches(state.TradeId)||binding.Owner!=state.Owner||binding.BindingId!=state.BindingId||state.BookId!=position.BookId)
                throw Error("settlement_scope","Every valuation state must belong to its exact held owner, binding, book and quantity.");
            Instruments[indexes[position.ValuationId]].ValidateValuationState(state);
        }
        // Unpaid CashPaymentInstrument bindings with empty allocation history, nonzero holding
        // quantity, no binding-specific discounting and identical knowledge coverage have
        // unit outstanding = 1 and no future cash transitions, so they share one unit scope
        // while keeping every binding's own RecordedCashValuation intact in Setup.BindingStates.
        sharedCashBindings=[];
        foreach(var group in Positions
            .Where(p=>p.Coverage is null&&Instruments[indexes[p.ValuationId]] is CashPaymentInstrument&&
                Setup.BindingStates.TryGetValue(new(p.Owner,p.BindingId),out var state)&&
                state is RecordedCashValuation { Allocations.IsEmpty: true } cash&&
                cash.Quantity.Amount!=default&&
                !Setup.BindingDiscounting.ContainsKey(new(p.Owner,p.BindingId))&&
                !Setup.PhysicalOptionValueBindings.ContainsKey(new(p.Owner,p.BindingId))&&
                !Setup.CashOptionValueBindings.ContainsKey(new(p.Owner,p.BindingId)))
            .GroupBy(p=>{var cash=(RecordedCashValuation)Setup.BindingStates[new(p.Owner,p.BindingId)];return (p.ValuationId,cash.SourceContextId,cash.KnownThrough);}))
        {
            var representative=group.Select(p=>new MeasureBinding(p.Owner,p.BindingId))
                .OrderBy(b=>b.Owner.Kind).ThenBy(b=>b.Owner.Id).ThenBy(b=>b.BindingId).First();
            foreach(var p in group)sharedCashBindings[new(p.Owner,p.BindingId)]=representative;
        }
        Scopes=Positions.Select(ScopeKey).Distinct().OrderBy(s=>s.ValuationId)
            .ThenBy(s=>s.Coverage?.From).ThenBy(s=>s.Coverage?.To)
            .ThenBy(s=>s.BindingState?.Owner.Kind).ThenBy(s=>s.BindingState?.Owner.Id).ThenBy(s=>s.BindingState?.BindingId)
            .ThenBy(s=>s.PricingBinding?.Owner.Kind).ThenBy(s=>s.PricingBinding?.Owner.Id).ThenBy(s=>s.PricingBinding?.BindingId)
            .Select(s=>new UnitValuationScope(Instruments[indexes[s.ValuationId]],s.Coverage,s.BindingState,s.PricingBinding)).ToImmutableArray();
        scopeIndexes=Scopes.Select((s,n)=>(s,n)).ToDictionary(x=>(x.s.Instrument.Id,x.s.Coverage,x.s.BindingState,x.s.PricingBinding),x=>x.n);
        Books=Positions.Select((p,n)=>(p,n)).GroupBy(x=>x.p.BookId).OrderBy(g=>g.Key)
            .Select(g=>new Book(g.Key,g.Select(x=>(x.n,scopeIndexes[ScopeKey(x.p)])).ToImmutableArray(),Positions)).ToImmutableArray();
    }
    private (Guid ValuationId,DeliveryCoverage? Coverage,MeasureBinding? BindingState,MeasureBinding? PricingBinding) ScopeKey(RiskPosition p)
    {
        var binding=new MeasureBinding(p.Owner,p.BindingId);
        MeasureBinding? stateKey=Setup.BindingStates.ContainsKey(binding)?sharedCashBindings.GetValueOrDefault(binding,binding):null;
        MeasureBinding? pricingKey=(Setup.PhysicalOptionValueBindings.ContainsKey(binding)||Setup.CashOptionValueBindings.ContainsKey(binding))?binding:null;
        return (p.ValuationId,p.Coverage,stateKey,pricingKey);
    }
    // The index of a holding's unit valuation in Scopes and in this portfolio's declarations.
    internal int ScopeIndex(RiskPosition position)=>scopeIndexes[ScopeKey(position)];
    public ImmutableArray<BookRiskFactors> RiskFactors(CurveModel model,MarketSnapshot snapshot,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        var declarations=Declare(snapshot);
        var market=model.Build(snapshot,declarations.SelectMany(d=>d.Dependencies).Distinct().ToImmutableArray(),cancellation);
        return RiskFactors(market,declarations,cancellation);
    }
    internal ImmutableArray<BookRiskFactors> RiskFactors(CurveBuild market,ImmutableArray<UnitPricingContract> declarations,CancellationToken cancellation)
        =>RiskFactors(market.Pricing,declarations,cancellation);
    internal ImmutableArray<BookRiskFactors> RiskFactors(PreparedValuationEnvironment market,ImmutableArray<UnitPricingContract> declarations,CancellationToken cancellation)
    {
        var context=new UnitValuationContext(market.Snapshot,Setup,market,cancellation:cancellation);
        var byScope=Scopes.Select((scope,n)=>
        {
            cancellation.ThrowIfCancellationRequested();
            var unitContext=context.For(declarations[n],scope.Coverage,scope.BindingState is {} binding?Setup.BindingStates[binding]:null,scope.PricingBinding);
            var supplied=scope.Instrument.MarketFactors(unitContext);
            var expected=unitContext.ResolveFactors(declarations[n].Dependencies);
            if(supplied.IsDefault||supplied.Any(f=>f is null)||supplied.Select(f=>f.Input).Distinct().Count()!=supplied.Length||
                !supplied.ToHashSet().SetEquals(expected))
                throw Error("risk_contract","An instrument's factor list must match its complete declared inputs in this exact context.");
            return (Key:(scope.Instrument.Id,scope.Coverage,scope.BindingState,scope.PricingBinding),Factors:supplied);
        }).ToDictionary(p=>p.Key,p=>p.Factors);
        return Books.Select(book=>
        {
            cancellation.ThrowIfCancellationRequested();
            var supplied=Positions.Where(p=>p.BookId==book.Id).Select(ScopeKey).Distinct()
                .SelectMany(id=>byScope[id]).DistinctBy(f=>f.Input).OrderBy(f=>f.Input.Series.Id).ToImmutableArray();
            return new BookRiskFactors(book.Id,supplied);
        }).ToImmutableArray();
    }
    public ImmutableArray<UnitPricingContract> Declare(MarketSnapshot snapshot)=>Declare(snapshot,null);
    internal ImmutableArray<UnitPricingContract> Declare(MarketSnapshot snapshot,DateTimeOffset? calculationAt)
    {
        var context=new UnitValuationContext(snapshot,Setup,calculationAt:calculationAt);
        var lifecycleInstruments=Scopes.Where(s=>s.BindingState is not null).Select(s=>s.Instrument.Id).ToHashSet();
        return Scopes.Select(scope=>
        {
            var instrument=scope.Instrument;
            var c=instrument.DeclareScope(context.ForCoverage(scope.Coverage,scope.BindingState is {} binding?Setup.BindingStates[binding]:null,scope.PricingBinding),lifecycleInstruments.Contains(instrument.Id));
            if(c is null||c.Id!=instrument.Id||string.IsNullOrWhiteSpace(c.ModelVersion)||c.Dependencies.IsDefault||
                c.Dependencies.Distinct().Count()!=c.Dependencies.Length||c.Quantity!=instrument.UnitQuantity.Specification||
                c.Currency!=instrument.Currency||instrument.UnitQuantity.Amount!=ExactDecimal.Parse("1"))
                throw Error("risk_contract","Each unit instrument requires a complete versioned dependency declaration, currency and normalized unit basis.");
            c.RequireInputs();Money.RequireKey(c.Currency);Money.RequireKey(c.Quantity);
            if(c.Currency.Revision!=c.Quantity.Revision)throw Error("risk_contract","Currency and quantity require the same exact reference revision.");
            var retained=instrument.RetainedScheduleIdentity;
            var identity=c.ScheduleIdentity is null?retained:retained is null||retained==c.ScheduleIdentity?c.ScheduleIdentity:
                DefinitionIdentity.CanonicalTerm(new object[]{"unit_and_retained_schedule_v1",c.ScheduleIdentity,retained});
            return c with{ScheduleIdentity=identity,SettlementProjections=instrument.SettlementProjections};
        }).ToImmutableArray();
    }
    internal ImmutableArray<UnitPricingContract> ResolvePriceSteps(PreparedValuationEnvironment market,ImmutableArray<UnitPricingContract> declarations,CancellationToken ct)
    {
        if(declarations.Length!=Scopes.Length)throw Error("risk_contract","Retain every original unit declaration before resolving model metadata.");
        var context=new UnitValuationContext(market.Snapshot,Setup,market,cancellation:ct);
        return [..Scopes.Select((scope,n)=>
        {
            ct.ThrowIfCancellationRequested();var original=declarations[n];
            var selected=context.For(original,scope.Coverage,scope.BindingState is {} binding?Setup.BindingStates[binding]:null,scope.PricingBinding);
            var resolved=original with{PriceSteps=scope.Instrument.ResolvePriceSteps(selected,original)};
            resolved.RequireInputs();return resolved;
        })];
    }
    internal PortfolioValue PV(CurveBuild market,ImmutableArray<UnitPricingContract> declarations,CurveBuild? baseMarket=null,
        PortfolioValue? baseValue=null,CancellationToken ct=default,RiskDetail detail=RiskDetail.Holdings)
        =>PV(market.Pricing,declarations,baseMarket is null?null:baseMarket.Pricing,baseValue,ct,detail);
    internal PortfolioValue PV(PreparedValuationEnvironment market,ImmutableArray<UnitPricingContract> declarations,PreparedValuationEnvironment? baseMarket=null,
        PortfolioValue? baseValue=null,CancellationToken ct=default,RiskDetail detail=RiskDetail.Holdings)
    {
        if(declarations.Length!=Scopes.Length||(baseMarket is null)!=(baseValue is null)||
            baseMarket is not null&&(!market.Compatible(baseMarket)||
                !ReferenceEquals(baseValue!.Owner,this)||!ReferenceEquals(baseValue.Market.Identity,baseMarket.Identity)||
                !baseValue.Declarations.SequenceEqual(declarations)))
            throw Error("instrument_context","Unit reuse requires complete declarations and the same pinned base inputs.");
        if(Setup.Interval is not null && market.NativeIntervalScenario is null)
            throw Error("ppa_context","This interval consumer requires its exact native quote scenario; connected output overlays are unsupported.");
        var session=Setup.Interval?.Session(market.NativeIntervalScenario??throw Error("ppa_context","Interval valuation requires an exact native market scenario."),baseValue?.IntervalSession);
        var context=new UnitValuationContext(market.Snapshot,Setup,market,cancellation:ct,intervalSession:session);
        var unit=ImmutableArray.CreateBuilder<ExactMoney>(Scopes.Length);var calls=0;var parts=new ImmutableArray<ValueComponent>[Scopes.Length];var entries=new ImmutableArray<InstrumentEntryValue>[Scopes.Length];
        var unknown = new int[Scopes.Length];
        var groups = new ImmutableArray<ExerciseGroupContribution>[Scopes.Length];
        var quantitySwings = new SwingQuantityRightValue?[Scopes.Length];
        var reports = new ImmutableArray<ExerciseGroupValue>[Scopes.Length];
        var measures=new Dictionary<(Guid,DeliveryCoverage?),ValueMeasureSet>();
        for(var n=0;n<Scopes.Length;n++)
        {
            ct.ThrowIfCancellationRequested();var contract=declarations[n];
            if(contract.Id!=Scopes[n].Instrument.Id)throw Error("risk_contract","Declaration ordering must match exact instrument identities.");
            contract.Time.Require(market.LifecycleAt,market.CalculationAt);
            var affected=baseMarket is null||
                contract.Time.Use!=ValuationTimeDependency.TimeUse.Independent&&market.CalculationAt!=baseMarket.CalculationAt||
                contract.Volatility.Any(v=>market.VolatilityOffset(v.Id)!=baseMarket!.VolatilityOffset(v.Id))||
                !market.Unchanged(baseMarket,contract.Dependencies,ct);
            var scope=Scopes[n];
            var unitContext=context.For(contract,scope.Coverage,scope.BindingState is {} binding?Setup.BindingStates[binding]:null,scope.PricingBinding);
            ExactMoney value;
            if(affected)
            {
                var result=scope.Instrument.PV(unitContext);
                if(result is null||!ReferenceEquals(result.Context,unitContext))
                    throw Error("instrument_context","A unit PV must belong to this exact instrument/scenario valuation context.");
                if(result.Money is null||result.Quantity!=contract.Quantity)
                    throw Error("risk_quantity","A unit PV must retain its declared quantity denominator.");
                value=result.Money;parts[n]=unitContext.Components;entries[n]=unitContext.Entries;groups[n]=unitContext.ExerciseGroups;
                quantitySwings[n] = unitContext.HeldQuantitySwing;
                reports[n]=unitContext.HeldGroupValues;unknown[n]=unitContext.UnassessedDays;
                if(!parts[n].IsEmpty&&parts[n].Aggregate(ExactMoney.FromMoney(new(default,value.Currency)),(sum,c)=>sum.Add(c.Value))!=value)
                    throw Error("valuation_components","Value components must sum exactly to their unit value.");
            }
            else{value=baseValue!.UnitValues[n];parts[n]=baseValue.UnitComponents[n];entries[n]=baseValue.UnitEntries[n];groups[n]=baseValue.UnitExerciseGroups[n];
                quantitySwings[n] = baseValue.ScopeQuantitySwings[n];
                reports[n]=baseValue.ScopeGroupValues[n];unknown[n]=baseValue.UnitUnassessedDays[n];}
            if (!entries[n].IsEmpty || !groups[n].IsEmpty)
            {
                var entryValue = entries[n].Aggregate(ExactMoney.Parse("0", value.Currency), (sum, e) => sum.Add(e.Value));
                var partition = groups[n].Aggregate(entryValue, (sum, g) => sum.Add(g.Value));
                var expected = value;
                if (quantitySwings[n] is not null)
                {
                    var size = Setup.BindingStates[scope.BindingState!].Quantity.Amount;
                    partition = partition.Scale(size);
                    if (quantitySwings[n]?.Counted is {} counted) partition = partition.Add(counted);
                    expected = value.Scale(size);
                }
                if (partition != expected)
                    throw Error("valuation_entries", "Signed membership and right contributions must sum exactly to their binding value.");
            }
            if(baseValue is null && unitContext.Measures is {} companion)
                measures.Add((contract.Id,Scopes[n].Coverage),companion);
            if(value.Currency!=contract.Currency)throw Error("risk_currency","An instrument must retain its declared output currency.");
            unit.Add(value);if(affected)calls++;
        }
        var units=unit.MoveToImmutable();var results=detail==RiskDetail.Holdings?new ExactMoney[Positions.Length]:[];
        var totals=baseValue?.Totals.ToDictionary(t=>(t.BookId,t.Currency),t=>t.Value)??new();
        var applications=0;
        foreach(var book in Books)applications+=book.PV(Positions,units,baseValue,results,totals,ct);
        var baseMeasures=baseValue?.BaseMeasures??AggregateMeasures(measures);
        // A position's components scale its unit's by the held quantity; present-value positions carry no basis, so they still sum to it.
        var positionParts=parts.All(p=>p.IsEmpty)?[..results.Select(_=>ImmutableArray<ValueComponent>.Empty)]:results.Select((value,index)=>
        {
            var p=Positions[index];var own=parts[scopeIndexes[ScopeKey(p)]];
            if(own.IsEmpty)return ImmutableArray<ValueComponent>.Empty;
            var scaled=own.Select(c=>new ValueComponent(c.Name,c.Value.Scale(p.Quantity.Amount))).ToImmutableArray();
            if(scaled.Aggregate(ExactMoney.FromMoney(new(default,value.Currency)),(sum,c)=>sum.Add(c.Value))!=value)
                throw Error("valuation_components","Position components must sum exactly to the position value.");
            return scaled;
        }).ToImmutableArray();
        var positionEntries=results.Select((value,index)=>
        {
            var position=Positions[index];
            return entries[scopeIndexes[ScopeKey(position)]].Select(e=>e with{Value=e.Value.Scale(position.Quantity.Amount)}).ToImmutableArray();
        }).ToImmutableArray();
        var positionGroups = results.Select((_, index) =>
        {
            var position = Positions[index];
            return groups[scopeIndexes[ScopeKey(position)]].Select(g => g with { Value = g.Value.Scale(position.Quantity.Amount) }).ToImmutableArray();
        }).ToImmutableArray();
        var positionUnknown=Positions.Select(position=>unknown[scopeIndexes[ScopeKey(position)]]).ToImmutableArray();
        var bookUnknown=Positions.Select((position,n)=>(position.BookId,position.FixedBasis.Currency,Count:positionUnknown[n]))
            .GroupBy(p=>(p.BookId,p.Currency)).ToDictionary(g=>g.Key,g=>g.Sum(p=>p.Count));
        return new(this,market,declarations,results.ToImmutableArray(),totals.OrderBy(p=>p.Key.Item1).ThenBy(p=>p.Key.Item2.Code,StringComparer.Ordinal)
            .Select(p=>new BookCurrencyValue(p.Key.Item1,p.Key.Item2,p.Value){UnassessedDays=bookUnknown[p.Key]}).ToImmutableArray(),units,calls,applications,session,baseMeasures,context.SideCalculations)
            {UnitUnassessedDays=[..unknown],PositionUnassessedDays=positionUnknown,UnitComponents=[..parts],PositionComponents=positionParts,UnitEntries=[..entries],PositionEntries=positionEntries,
                ScopeQuantitySwings=[..quantitySwings], PositionQuantitySwings=[..results.Select((_,n)=>quantitySwings[scopeIndexes[ScopeKey(Positions[n])]])],
                ScopeGroupValues=[..reports],PositionGroupValues=[..results.Select((_,n)=>reports[scopeIndexes[ScopeKey(Positions[n])]])],
                UnitExerciseGroups=[..groups], PositionExerciseGroups=positionGroups};
    }
    private ImmutableArray<BookValueMeasures> AggregateMeasures(Dictionary<(Guid,DeliveryCoverage?),ValueMeasureSet> units)
    {
        var totals=new Dictionary<(Guid Book,ReferenceKey Currency),MeasureAccumulator>();
        var bindings=new Dictionary<(Guid Book,ReferenceKey Currency),List<MeasureBinding>>();
        foreach(var position in Positions)
        {
            if(!units.TryGetValue((position.ValuationId,position.Coverage),out var measures))continue;
            var key=(position.BookId,measures.Currency);
            if(!totals.TryGetValue(key,out var total))
            {totals.Add(key,total=new(measures.Currency));bindings.Add(key,[]);}
            bindings[key].Add(new(position.Owner,position.BindingId));
            total.Add(measures.Scale(position.Quantity.Amount));
        }
        return [..totals.OrderBy(p=>p.Key.Book).ThenBy(p=>p.Key.Currency.Code,StringComparer.Ordinal)
            .Select(p=>new BookValueMeasures(p.Key.Book,p.Key.Currency,p.Value.Finish(),[..bindings[p.Key]]))];
    }
    private static MarketDataException Error(string code,string message)=>new(code,message);
}
