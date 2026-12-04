using OpenEtrm.Shared.Calculation;
using System.Collections.Immutable;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Risk;

public sealed record ConnectedRiskBump(CurveShockCoordinate Coordinate,CurveShockTarget Target,PriceUnit Unit,ExactDecimal Size,string ConventionId)
{
    public const string Convention="absolute_curve_coordinate_symmetric_v1";
}
public sealed record ConnectedVolatilityBump(Guid SurfaceId,string Basis,ExactDecimal Size,string ConventionId)
{
    public const string AbsoluteConvention="absolute_annualized_volatility_symmetric_v1";
    public const string RelativeConvention="relative_annualized_volatility_symmetric_v1";
    public string Measure=>Basis==VolSurfaceShockDefault.Relative?"relativeVega":"vega";
    public ScenarioFactorUnit FactorUnit=>Basis==VolSurfaceShockDefault.Relative
        ?ScenarioFactorUnit.RelativeVolatility:ScenarioFactorUnit.AnnualizedVolatility;
    internal string ShiftConvention=>Basis==VolSurfaceShockDefault.Relative
        ?VolatilityShift.ParentMultiplicative:VolatilityShift.ParentAdditive;
}
public sealed record ExactVolatilitySensitivity(string Measure,ExactMoney Value,ScenarioFactorUnit FactorUnit,ExactDecimal PerUnit);
public sealed record ExactVolatilityRiskValues(ExactMoney Base,ExactMoney Up,ExactMoney Down,ExactMoney UpPnl,ExactMoney DownPnl,ExactVolatilitySensitivity Sensitivity);
public sealed record ExactVolatilityRiskBookTotal(Guid BookId,ExactVolatilityRiskValues Values)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;
}
public sealed record ExactVolatilityRiskPositionResult(Guid TradeId,Guid BindingId,Guid BookId,Guid ValuationId,ExactVolatilityRiskValues Values)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;
    public AccountingOwnerKey Owner{get;init;}=new(AccountingOwnerKind.Trade,TradeId);
    public ImmutableArray<ComponentRiskValues> Components{get;init;}=[];
    public (SwingQuantityRightValue Base, SwingQuantityRightValue Up, SwingQuantityRightValue Down)? QuantitySwing { get; init; }
    public ExerciseScenarioGroupValues? GroupValues { get; init; }
    public ImmutableArray<ExerciseGroupRiskValues> ExerciseGroups { get; init; } = [];
    public ImmutableArray<EntryRiskValues> Entries{get;init;}=[];
}
public sealed record ConnectedBookVolatilityRiskFactor(ConnectedVolatilityBump Bump,ImmutableArray<ExactVolatilityRiskBookTotal> Totals,
    ConnectedScenarioReceipt UpScenario,ConnectedScenarioReceipt DownScenario,ConnectedScenarioWork UpWork,ConnectedScenarioWork DownWork)
{
    public ImmutableArray<ExactVolatilityRiskPositionResult> Positions{get;init;}=[];
}
public sealed record ConnectedRiskWork(int PositionCount,int UniqueValuations,int UniqueMarketContracts,int ScenarioCount,int UnitPricerCalls,
    int QuantityApplications,int PreparationScenarioCount)
{
    public long UnitScenarioCandidates=>(long)UniqueValuations*ScenarioCount;
    public long ReusedUnitScenarioValues=>UnitScenarioCandidates-UnitPricerCalls;
    public int UniqueInstruments{get;init;}=UniqueValuations;
    public int VolumeComputations{get;init;}
    public int UniqueSideCalculations{get;init;}
    public int ResolvedCurveMonths{get;init;}
    public int ReusedCurveMonths{get;init;}
    public int CalibratedBlocks{get;init;}
    public int ReusedBlocks{get;init;}
    public long RowEvaluations{get;init;}
    public long ScheduleGraphEvaluatedNodes{get;init;}
    public long ScheduleGraphReusedReads{get;init;}
}
public sealed record ConnectedScenarioWork(GraphWork Graph,int UnitPricerCalls,int ReusedUnitValues);
// Completed factors retain replay evidence, not executable sessions or their
// per-scenario caches. The prepared parent owns the shared calculation graph.
public sealed record ConnectedScenarioReceipt(string Id,string? ParentId,int Depth,string ManifestId,
    ImmutableArray<ResolvedCurveShift> Shifts)
{
    public DateTimeOffset CalculationAt{get;init;}
    public ClockChange? Clock{get;init;}
    public ImmutableArray<VolatilityShift> Volatility{get;init;}=[];
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? VolatilityDynamics{get;init;}
}
public sealed record ConnectedBookRiskFactor(ConnectedRiskBump Bump,ImmutableArray<ExactRiskBookTotal> Totals,
    ConnectedScenarioReceipt UpScenario,ConnectedScenarioReceipt DownScenario,ConnectedScenarioWork UpWork,ConnectedScenarioWork DownWork)
{
    public ImmutableArray<ExactRiskPositionResult> Positions{get;init;}=[];
}
public sealed record ConnectedBookRiskRun(Guid SnapshotId,string NumericalPolicy,ImmutableArray<UnitPricingContract> Contracts,
    ImmutableArray<BookCurrencyValue> BaseValues,ImmutableArray<ConnectedBookRiskFactor> Factors,ConnectedRiskWork Work,ConnectedScenario Scenario)
{
    public ImmutableArray<ConnectedBookVolatilityRiskFactor> VolatilityFactors{get;init;}=[];
    public ImmutableArray<BookValueMeasures> BaseMeasures{get;init;}=[];
    public RiskDetail Detail{get;init;}=RiskDetail.Books;
    public ImmutableArray<ExactRiskPositionValue> BasePositions{get;init;}=[];
    public string? VolatilityDynamics=>Scenario.VolatilityDynamics;
}
public sealed record ConnectedGroupedRiskRun(Guid SnapshotId,ImmutableArray<ConnectedBookRiskRun> Groups,ConnectedRiskWork Work,GraphWork GraphWork);
public sealed record ConnectedHoldingIdentity(int Group,Guid TradeId,Guid BindingId,Guid BookId,Guid ValuationId,ReferenceKey Currency)
{public AccountingOwnerKey Owner{get;init;}=new(AccountingOwnerKind.Trade,TradeId);}
public sealed record ConnectedPreparationCounters(long EvaluatedNodes,long ReusedReads,int VolumeComputations);
public sealed class PreparedConnectedPortfolioRisk
{
    public ConnectedValuation Valuation{get;}
    public ConnectedScenario Scenario=>Valuation.Scenario;
    // Cumulative prepared state, sampled by a subsequent operation to report
    // its increment without charging prior shared work again.
    public ConnectedPreparationCounters PreparationCounters
    {
        get
        {
            var evaluated=0L;var reused=0L;
            for(var current=Scenario;current is not null;current=current.Parent)
            {evaluated+=current.Work.EvaluatedNodes;reused+=current.Work.ReusedReads;}
            var volumes=Portfolios.Select(p=>p.Setup.Interval).OfType<IntervalValuationInputs>()
                .Distinct(ReferenceEqualityComparer.Instance).Cast<IntervalValuationInputs>().Sum(i=>i.VolumeComputations);
            return new(evaluated,reused,volumes);
        }
    }

    private readonly ImmutableArray<QuoteFactor> baseFactors;
    private readonly ImmutableArray<CurveRequest> inputDependencies;
    private readonly Lazy<ImmutableArray<QuoteFactor>> factors;
    public ImmutableArray<QuoteFactor> Factors=>factors.Value;
    private readonly Lazy<ImmutableDictionary<(AccountingOwnerKey Owner,Guid BindingId),ImmutableHashSet<InputKey>>> declaredPriceInputs;
    // The live price inputs each holding's unit valuation reaches through its declared dependencies. Dependencies
    // identify the repricing a factor can affect; they assign no exposure.
    public ImmutableDictionary<(AccountingOwnerKey Owner,Guid BindingId),ImmutableHashSet<InputKey>> DeclaredPriceInputs=>declaredPriceInputs.Value;
    private readonly Lazy<ImmutableDictionary<(AccountingOwnerKey Owner,Guid BindingId),ImmutableHashSet<Guid>>> declaredVolatilityInputs;
    public ImmutableDictionary<(AccountingOwnerKey Owner,Guid BindingId),ImmutableHashSet<Guid>> DeclaredVolatilityInputs=>declaredVolatilityInputs.Value;
    private readonly Lazy<ImmutableDictionary<InputKey,ExactDecimal>> declaredPriceSteps;
    // For each directly quoted live price input, the largest price step the held valuations declare for it. A step is a
    // model's own resolution in that price; it identifies no repricing and assigns no exposure.
    public ImmutableDictionary<InputKey,ExactDecimal> DeclaredPriceSteps=>declaredPriceSteps.Value;
    // Immutable source coverage, available before pricing any historical scenario.
    public ImmutableArray<ConnectedHoldingIdentity> Holdings=>[..Portfolios.SelectMany((p,n)=>p.Positions.Select(v=>
        new ConnectedHoldingIdentity(n,v.TradeId,v.BindingId,v.BookId,v.ValuationId,v.FixedBasis.Currency){Owner=v.Owner}))];
    public ImmutableArray<UnitPricingContract> UnitContracts=>[..Contracts.SelectMany(group=>group)];
    internal PreparedValuationEnvironment Market{get;}
    internal CurveBuild? IntervalBasis{get;}
    internal ImmutableArray<ValuationPortfolio> Portfolios{get;}
    internal ImmutableArray<ImmutableArray<UnitPricingContract>> Contracts{get;}
    internal PreparedConnectedPortfolioRisk? Parent{get;}
    internal ImmutableDictionary<CurveRequest,CurvePointKey> Bindings{get;}
    internal PreparedConnectedPortfolioRisk(ConnectedValuation valuation,PreparedValuationEnvironment market,ImmutableArray<ValuationPortfolio> portfolios,
        ImmutableArray<ImmutableArray<UnitPricingContract>> contracts,ImmutableArray<QuoteFactor> factors,ImmutableDictionary<CurveRequest,CurvePointKey> bindings,
        PreparedConnectedPortfolioRisk? parent=null,CurveBuild? intervalBasis=null,ImmutableArray<CurveRequest> inputDependencies=default)
    {
        Valuation=valuation;Market=market;IntervalBasis=intervalBasis;Portfolios=portfolios;Contracts=contracts;Parent=parent;Bindings=bindings;
        baseFactors=parent?.baseFactors??factors;
        this.inputDependencies=parent?.inputDependencies??(inputDependencies.IsDefault?[]:inputDependencies);
        this.factors=new(parent is null?()=>baseFactors:ResolveFactors);
        declaredPriceInputs=parent?.declaredPriceInputs??new(ResolveDeclaredPriceInputs);
        declaredVolatilityInputs=parent?.declaredVolatilityInputs??new(ResolveDeclaredVolatilityInputs);
        declaredPriceSteps=parent is null||!contracts.Equals(parent.Contracts)?new(ResolveDeclaredPriceSteps):parent.declaredPriceSteps;
    }
    private ImmutableDictionary<InputKey,ExactDecimal> ResolveDeclaredPriceSteps()
    {
        var steps=ImmutableDictionary.CreateBuilder<InputKey,ExactDecimal>();
        foreach(var step in Contracts.SelectMany(group=>group).SelectMany(contract=>contract.PriceSteps))
        {
            var input=DirectInput(step,Market.Factors([step.Dependency],default));
            if(!steps.TryGetValue(input,out var largest)||largest.CompareTo(step.Size)<0)steps[input]=step.Size;
        }
        return steps.ToImmutable();
    }
    // A step states a move of one quoted price. A dependency built from several inputs, or from another curve's quote,
    // has no single quote whose move it could be.
    internal static InputKey DirectInput(DeclaredPriceStep step,ImmutableArray<QuoteFactor> reached)=>
        reached is [{} quoted]&&quoted.Contract==step.Dependency.Contract&&quoted.Curves.Contains(step.Dependency.Curve)?quoted.Input:
            throw new MarketDataException("risk_price_step","A declared price step needs its dependency to be one directly quoted live price input.");
    private ImmutableDictionary<(AccountingOwnerKey,Guid),ImmutableHashSet<InputKey>> ResolveDeclaredPriceInputs()
    {
        var holdings=ImmutableDictionary.CreateBuilder<(AccountingOwnerKey,Guid),ImmutableHashSet<InputKey>>();
        for(var group=0;group<Portfolios.Length;group++)
        {
            var portfolio=Portfolios[group];
            var reached=Contracts[group].Select(contract=>Market.Factors(contract.Dependencies,default).Select(factor=>factor.Input).ToImmutableHashSet()).ToArray();
            foreach(var position in portfolio.Positions)holdings.Add((position.Owner,position.BindingId),reached[portfolio.ScopeIndex(position)]);
        }
        return holdings.ToImmutable();
    }
    private ImmutableDictionary<(AccountingOwnerKey,Guid),ImmutableHashSet<Guid>> ResolveDeclaredVolatilityInputs()
    {
        var holdings=ImmutableDictionary.CreateBuilder<(AccountingOwnerKey,Guid),ImmutableHashSet<Guid>>();
        for(var group=0;group<Portfolios.Length;group++)
        {
            var portfolio=Portfolios[group];
            var vols=Contracts[group].Select(contract=>contract.Volatility.Select(v=>v.Id).ToImmutableHashSet()).ToArray();
            foreach(var position in portfolio.Positions)holdings.Add((position.Owner,position.BindingId),vols[portfolio.ScopeIndex(position)]);
        }
        return holdings.ToImmutable();
    }
    /// <summary>
    /// The graph points the held instruments are priced from: the binding of each dependency they declare, each point once, in the
    /// order of their declarations.
    /// </summary>
    public ImmutableArray<CurvePointKey> DeclaredPoints=>Contracts.SelectMany(group=>group).SelectMany(contract=>contract.Dependencies).Concat(inputDependencies)
        .Select(dependency=>Bindings.TryGetValue(dependency,out var point)?point:
            throw new MarketDataException("risk_dependency","Every declared pricing dependency requires its exact connected binding."))
        .Distinct().ToImmutableArray();
    private ImmutableArray<QuoteFactor> ResolveFactors()
    {
        // Declarations belong to the immutable plan. Only quote-coordinate
        // offsets change their displayed base value; output interventions do not.
        var offsets=new Dictionary<InputKey,ExactDecimal>();
        for(var current=this;current.Parent is not null;current=current.Parent)
            foreach(var shift in current.Scenario.Shifts)
                if(shift.Coordinate==CurveShockCoordinate.MarketQuote&&shift.Input is{} input)
                    offsets[input]=offsets.GetValueOrDefault(input)+shift.Size;
        if(offsets.Count==0)return baseFactors;
        return baseFactors.Select(factor=>offsets.TryGetValue(factor.Input,out var offset)?
            factor with{BaseValue=factor.BaseValue+offset}:factor).ToImmutableArray();
    }
}

public static partial class RiskEngine
{
    public static PreparedConnectedPortfolioRisk PrepareConnectedInputs(ConnectedValuation valuation,ImmutableDictionary<CurveRequest,CurvePointKey> bindings,
        ImmutableArray<CurveRequest> dependencies,CurveBuild authority,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        if(valuation is null||authority is null||bindings is null||dependencies.IsDefaultOrEmpty||dependencies.Distinct().Count()!=dependencies.Length||
            dependencies.Any(d=>!bindings.ContainsKey(d))||valuation.Scenario.Depth!=0||!authority.Snapshot.HasSameInputs(valuation.Snapshot))
            throw Error("instrument_context","Retain an explicit nonempty input-only dependency set under its original admitted source graph and authority.");
        var market=valuation.Market(bindings,authority,cancellation,authority.BindConnected(valuation,bindings,cancellation));
        return new(valuation,market,[],[],market.Factors(dependencies,cancellation),bindings,inputDependencies:dependencies);
    }
    public static PreparedConnectedPortfolioRisk PrepareConnected(ConnectedValuation valuation,ImmutableDictionary<CurveRequest,CurvePointKey> bindings,
        ImmutableArray<ValuationPortfolio> portfolios,CurveBuild? authority=null,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        if(valuation is null)throw Error("instrument_context","Supply the prepared connected valuation and exact pricing bindings.");
        var contracts=DeclarePortfolios(portfolios,valuation.Snapshot);
        var intervalBases=portfolios.Where(p=>p.Setup.Interval is not null).Select(p=>p.Setup.Interval!.BaseMarket).Distinct().ToArray();
        if(intervalBases.Length>1)throw Error("ppa_context","One market partition requires one shared prepared interval market.");
        // Interval consumers retain prepared native values; every consumer still
        // resolves prices through the complete shared connected bindings.
        var intervalBasis=intervalBases.SingleOrDefault();
        if(portfolios.Any(p=>p.Instruments.Any(i=>i.RequiresNativeProgramMarket)))
            intervalBasis??=authority??throw Error("native_program_context","Retained programs require the complete qualified native market authority.");
        var market=valuation.Market(bindings,authority,cancellation,intervalBasis?.BindConnected(valuation,bindings,cancellation));
        var factors=QuoteFactors.Union(portfolios.SelectMany((portfolio,n)=>portfolio.RiskFactors(market,contracts[n],cancellation))
            .SelectMany(book=>book.Factors));
        market.RequireInputs(contracts.SelectMany(g=>g));
        var resolved=portfolios.Select((p,n)=>p.ResolvePriceSteps(market,contracts[n],cancellation)).ToImmutableArray();
        return new(valuation,market,portfolios,resolved,factors,bindings,intervalBasis:intervalBasis);
    }
    public static PreparedConnectedPortfolioRisk WithShifts(PreparedConnectedPortfolioRisk prepared,ImmutableArray<CurveShift> shifts,CancellationToken cancellation=default)
        =>WithLayer(prepared,shifts,null,[],cancellation);
    public static PreparedConnectedPortfolioRisk WithClock(PreparedConnectedPortfolioRisk prepared,ClockChange clock,CancellationToken cancellation=default)
        =>WithLayer(prepared,[],clock,[],cancellation);
    public static PreparedConnectedPortfolioRisk WithLayer(PreparedConnectedPortfolioRisk prepared,ImmutableArray<CurveShift> shifts,ClockChange? clock,
        ImmutableArray<VolatilityShift> volatility,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        if(prepared is null)throw Error("instrument_context","Supply the exact prepared connected parent.");
        var scenario=prepared.Scenario.WithLayer(shifts,clock,volatility,cancellation);
        var valuation=prepared.Valuation.WithScenario(scenario);
        var environment=ConnectedValuation.WithScenario(prepared.Market,valuation,prepared.IntervalBasis?.BindConnected(valuation,prepared.Bindings,cancellation));
        environment.RequireInputs(prepared.Contracts.SelectMany(g=>g));
        var contracts=environment.CalculationAt==prepared.Market.CalculationAt&&volatility.IsEmpty
            &&!(scenario.VolatilityDynamics==VolSurfaceDynamics.StickyMoneynessModel&&!shifts.IsEmpty)?prepared.Contracts:
            prepared.Portfolios.Select((p,n)=>p.ResolvePriceSteps(environment,prepared.Contracts[n],cancellation)).ToImmutableArray();
        return new(valuation,environment,
            prepared.Portfolios,contracts,[],prepared.Bindings,prepared,prepared.IntervalBasis);
    }
    public static ConnectedGroupedRiskRun CalculateExact(PreparedConnectedPortfolioRisk prepared,ImmutableArray<ConnectedRiskBump> bumps,
        string numericalPolicy,CancellationToken cancellation=default,RiskDetail detail=RiskDetail.Holdings)
        =>CalculateExact(prepared,bumps,[],numericalPolicy,cancellation,detail);
    public static ConnectedGroupedRiskRun CalculateExact(PreparedConnectedPortfolioRisk prepared,ImmutableArray<ConnectedRiskBump> bumps,
        ImmutableArray<ConnectedVolatilityBump> volatilityBumps,string numericalPolicy,CancellationToken cancellation=default,RiskDetail detail=RiskDetail.Holdings)
    {
        cancellation.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(detail))throw Error("risk_detail","Choose holding details or book totals explicitly.");
        if(numericalPolicy!=ExactNumericalPolicy)throw Error("risk_policy","Select the exact rational symmetric repricing policy explicitly.");
        if(prepared is null)throw Error("instrument_context","Supply the exact prepared connected portfolio.");
        if(bumps.IsDefault||bumps.Any(bump=>bump is null||bump.Target is null||bump.Unit is null||bump.Size.CompareTo(default)<=0||bump.ConventionId!=ConnectedRiskBump.Convention))
            throw Error("risk_bump","Supply explicit positive symmetric curve-coordinate bumps, or an explicit empty list for base valuation.");
        var one=ExactDecimal.Parse("1");
        if(volatilityBumps.IsDefault||volatilityBumps.Any(bump=>bump is null||bump.SurfaceId==Guid.Empty||
            bump.Size.CompareTo(default)<=0||bump.Size.CompareTo(one)>=0||
            !(bump.Basis==VolSurfaceShockDefault.Absolute&&bump.ConventionId==ConnectedVolatilityBump.AbsoluteConvention||
              bump.Basis==VolSurfaceShockDefault.Relative&&bump.ConventionId==ConnectedVolatilityBump.RelativeConvention))||
            volatilityBumps.Select(b=>(b.SurfaceId,b.Basis)).Distinct().Count()!=volatilityBumps.Length)
            throw Error("risk_bump","Supply distinct explicit positive volatility surface bumps below 1 with matching absolute or relative symmetric conventions.");
        if(!bumps.IsEmpty||!volatilityBumps.IsEmpty)RequireStaticDerivatives(prepared.UnitContracts);
        var portfolios=prepared.Portfolios;var contracts=prepared.Contracts;
        var calculation=new PortfolioRiskCalculation(prepared.Market,portfolios,contracts,detail,cancellation);
        var bases=calculation.Bases;
        var factors=portfolios.Select(_=>ImmutableArray.CreateBuilder<ConnectedBookRiskFactor>()).ToArray();
        var volFactors=portfolios.Select(_=>ImmutableArray.CreateBuilder<ConnectedBookVolatilityRiskFactor>()).ToArray();
        var graph=default(GraphWork);
        foreach(var bump in bumps)
        {
            cancellation.ThrowIfCancellationRequested();
            var shift=new CurveShift(bump.Coordinate,bump.Target,bump.Unit,bump.Size,CurveShift.ParentAdditive);
            var upScenario=prepared.Scenario.WithShifts([shift],cancellation);
            var downScenario=prepared.Scenario.WithShifts([shift with{Size=default(ExactDecimal)-bump.Size}],cancellation);
            var upMarket=ConnectedValuation.WithScenario(prepared.Market,prepared.Valuation.WithScenario(upScenario),prepared.IntervalBasis?.BindConnected(prepared.Valuation.WithScenario(upScenario),prepared.Bindings,cancellation));
            var downMarket=ConnectedValuation.WithScenario(prepared.Market,prepared.Valuation.WithScenario(downScenario),prepared.IntervalBasis?.BindConnected(prepared.Valuation.WithScenario(downScenario),prepared.Bindings,cancellation));
            upMarket.RequireInputs(prepared.UnitContracts);
            downMarket.RequireInputs(prepared.UnitContracts);
            var measurements=calculation.Measure(upMarket,downMarket,bump.Size,bump.Unit,cancellation);
            var upGraph=upScenario.Work;var downGraph=downScenario.Work;
            graph=AddGraphWork(graph,AddGraphWork(upGraph,downGraph));
            var upReceipt=Receipt(upScenario);var downReceipt=Receipt(downScenario);
            for(var group=0;group<portfolios.Length;group++)
            {
                cancellation.ThrowIfCancellationRequested();var measured=measurements[group];
                factors[group].Add(new(bump,measured.Totals,upReceipt,downReceipt,
                    new(upGraph,measured.UpPricerCalls,contracts[group].Length-measured.UpPricerCalls),
                    new(downGraph,measured.DownPricerCalls,contracts[group].Length-measured.DownPricerCalls)){Positions=measured.Positions});
            }
        }
        foreach(var bump in volatilityBumps)
        {
            cancellation.ThrowIfCancellationRequested();
            var upShift=new VolatilityShift(bump.SurfaceId,bump.Size,bump.ShiftConvention){ParallelSurface=true};
            var downShift=new VolatilityShift(bump.SurfaceId,default(ExactDecimal)-bump.Size,bump.ShiftConvention){ParallelSurface=true};
            var upScenario=prepared.Scenario.WithLayer([],null,[upShift],cancellation);
            var downScenario=prepared.Scenario.WithLayer([],null,[downShift],cancellation);
            var upValuation=prepared.Valuation.WithScenario(upScenario);
            var downValuation=prepared.Valuation.WithScenario(downScenario);
            var upMarket=ConnectedValuation.WithScenario(prepared.Market,upValuation,prepared.IntervalBasis?.BindConnected(upValuation,prepared.Bindings,cancellation));
            var downMarket=ConnectedValuation.WithScenario(prepared.Market,downValuation,prepared.IntervalBasis?.BindConnected(downValuation,prepared.Bindings,cancellation));
            upMarket.RequireInputs(prepared.UnitContracts);
            downMarket.RequireInputs(prepared.UnitContracts);
            var measurements=calculation.MeasureVolatility(upMarket,downMarket,bump,cancellation);
            var upGraph=upScenario.Work;var downGraph=downScenario.Work;
            graph=AddGraphWork(graph,AddGraphWork(upGraph,downGraph));
            var upReceipt=Receipt(upScenario);var downReceipt=Receipt(downScenario);
            for(var group=0;group<portfolios.Length;group++)
            {
                cancellation.ThrowIfCancellationRequested();var measured=measurements[group];
                volFactors[group].Add(new(bump,measured.Totals,upReceipt,downReceipt,
                    new(upGraph,measured.UpPricerCalls,contracts[group].Length-measured.UpPricerCalls),
                    new(downGraph,measured.DownPricerCalls,contracts[group].Length-measured.DownPricerCalls)){Positions=measured.Positions});
            }
        }
        var preparation=0;
        for(var current=prepared.Scenario;current is not null;current=current.Parent)
        {graph=AddGraphWork(graph,current.Work);if(current.Parent is not null)preparation++;}
        var scenarioCount=1+2*(bumps.Length+volatilityBumps.Length);
        var groups=portfolios.Select((portfolio,n)=>new ConnectedBookRiskRun(prepared.Valuation.Snapshot.Id,numericalPolicy,contracts[n],bases[n].Totals,
            factors[n].ToImmutable(),ConnectedWork(prepared,calculation,scenarioCount,preparation,[n]),prepared.Scenario)
            {VolatilityFactors=volFactors[n].ToImmutable(),Detail=detail,BasePositions=BasePositions(portfolio,bases[n],detail),BaseMeasures=bases[n].BaseMeasures}).ToImmutableArray();
        cancellation.ThrowIfCancellationRequested();
        return new(prepared.Valuation.Snapshot.Id,groups,
            ConnectedWork(prepared,calculation,scenarioCount,preparation,Enumerable.Range(0,portfolios.Length)),graph);
    }
    private static ConnectedRiskWork ConnectedWork(PreparedConnectedPortfolioRisk prepared,PortfolioRiskCalculation calculation,
        int scenarioCount,int preparation,IEnumerable<int> selected)
    {
        var indices=selected.ToArray();var contracts=indices.SelectMany(n=>prepared.Contracts[n]).ToArray();
        var intervals=indices.Select(n=>calculation.IntervalWork[n]).ToArray();
        return new(indices.Sum(n=>prepared.Portfolios[n].Positions.Length),contracts.Length,
            contracts.SelectMany(c=>c.Dependencies).Select(r=>r.Contract).Distinct().Count(),scenarioCount,
            indices.Sum(n=>calculation.Calls[n]),indices.Sum(n=>calculation.Applications[n]),preparation)
        {
            UniqueInstruments=indices.Sum(n=>prepared.Portfolios[n].Instruments.Length),
            VolumeComputations=indices.Select(n=>prepared.Portfolios[n].Setup.Interval).OfType<IntervalValuationInputs>()
                .Distinct(ReferenceEqualityComparer.Instance).Cast<IntervalValuationInputs>().Sum(i=>i.VolumeComputations),
            UniqueSideCalculations=intervals.Sum(w=>w.Sides),ResolvedCurveMonths=intervals.Sum(w=>w.Resolved),
            ReusedCurveMonths=intervals.Sum(w=>w.Reused),CalibratedBlocks=intervals.Sum(w=>w.Calibrated),ReusedBlocks=intervals.Sum(w=>w.ReusedBlocks),
            RowEvaluations=intervals.Sum(w=>w.Rows),ScheduleGraphEvaluatedNodes=intervals.Sum(w=>w.GraphNodes),ScheduleGraphReusedReads=intervals.Sum(w=>w.GraphReused)
        };
    }
    private static ConnectedScenarioReceipt Receipt(ConnectedScenario scenario)=>
        new(scenario.Id,scenario.ParentId,scenario.Depth,scenario.Plan.ManifestId,scenario.Shifts){CalculationAt=scenario.CalculationAt,Clock=scenario.Clock,Volatility=scenario.VolatilityShifts,VolatilityDynamics=scenario.VolatilityDynamics};
    private static GraphWork AddGraphWork(GraphWork left,GraphWork right)=>new(left.EvaluatedNodes+right.EvaluatedNodes,left.ReusedReads+right.ReusedReads,
        checked(left.AffectedNodes+right.AffectedNodes),left.TraversedAffectedEdges+right.TraversedAffectedEdges,left.EvaluatedWork+right.EvaluatedWork);
}
