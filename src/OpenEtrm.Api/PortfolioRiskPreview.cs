using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockTargetRequest(
    [property:JsonRequired] Guid DefinitionRevisionId,
    [property:JsonRequired] VolSurfaceProductRef Product);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBumpRequest(
    [property:JsonRequired] VolSurfaceShockTargetRequest Target,
    [property:JsonRequired] string Basis,
    [property:JsonRequired] string Size,
    [property:JsonRequired] string Convention);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShiftRequest(
    [property:JsonRequired] VolSurfaceShockTargetRequest Target,
    [property:JsonRequired] string Size,
    [property:JsonRequired] string Convention);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortfolioRiskRequest(FuturesReadRequest Context,ImmutableArray<Guid> BookIds,ImmutableArray<Guid> PortfolioIds,
    ImmutableArray<CurveBumpRequest> Bumps,string? Convention,string? NumericalPolicy,PortfolioValuationPolicy PricingPolicy,
    string? Detail=null,ImmutableArray<CurveShiftRequest> Stress=default,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<Guid>? TradeIds=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PortfolioJointRiskRequest? Joint=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PortfolioParametricRequest? Parametric=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PortfolioHistoricalRequest? Historical=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PortfolioMonteCarloRequest? MonteCarlo=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] PortfolioEconomicRiskRequest? Economic=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<VolSurfaceBumpRequest>? VolatilityBumps=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<VolSurfaceShiftRequest>? VolatilityStress=null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? VolatilityDynamics=null);

// Transport and presentation over the shared instrument valuation operation.
// Instrument materialization and pricing remain outside this report adapter.
public sealed partial class PortfolioRiskPreview(PreviewDatabase database)
{
    public const string Convention="portfolio_instrument_repricing_v1";
    // The most bumps one request takes: a holdings-detail result prices every position under each bump, a books-detail result keeps only book totals.
    public const int MaxHoldingsBumps=16,MaxBooksBumps=4096,MaxStress=16;
    public static object Limits=>new{maxHoldingsBumps=MaxHoldingsBumps,maxBooksBumps=MaxBooksBumps,maxStress=MaxStress,maxParts=RiskJobRun.MaxParts};
    private static readonly AmountFormat Display=new(12,CashTieRule.ToEven,false,true);
    private static PortfolioValuationPolicy PricingPolicy=>new(CurveModel.NumericalPolicy,RiskEngine.ExactNumericalPolicy,
        FuturesRisk.Implementation,SwapStore.Convention,RateCurveMath.Policy,DiscountInterpolation.Policy,QuoteBump.Convention,"trading_tick",1,"estimate_until_actual_v1",
        FuturesOptionValuationPolicy.Release2);
    internal static PortfolioValuationPolicy AccountingPricingPolicy=>PricingPolicy;
    // Whether a retained run was valued under the pricing policy the catalog states now. A page opens a retained run as a
    // scope's current report only then. A result that states no pricing policy is not.
    internal static bool UnderStatedPricingPolicy(JsonNode? result,PortfolioValuationPolicy? selected=null)=>
        result is JsonObject&&result["inputs"] is JsonObject inputs&&inputs["pricingPolicy"] is {} policy&&
        JsonNode.DeepEquals(policy,JsonSerializer.SerializeToNode(selected??PricingPolicy,RiskJobs.Json));
    internal sealed record Prepared(PortfolioRiskRequest Request,RiskDetail Detail,
        ImmutableArray<Guid> BookIds,ImmutableArray<JsonElement> Books,PortfolioValuation.Prepared Portfolio,
        ImmutableArray<PortfolioCurveBump> Bumps,ImmutableArray<PortfolioCurveShift> Stress,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> SupplementalMarkets)
    {internal PortfolioJointRisk.Resolved? Joint{get;init;} internal AlignedFactorHistory? History{get;init;}
        internal MonteCarloGeneration? Simulation{get;init;}
        internal bool RetainedReport{get;init;}
        internal PreparedLifecyclePortfolio? Economic{get;init;}
        internal ImmutableArray<PortfolioRiskAxis> HistoricalAxes{get;init;}=[];
        internal ImmutableArray<PortfolioCurveBump> HistoricalComparisonBumps{get;init;}=[];
        internal ImmutableArray<PortfolioVolSurfaceBump> VolatilityBumps{get;init;}=[];
        internal ImmutableArray<PortfolioVolSurfaceShift> VolatilityStress{get;init;}=[];}

    public async Task<object> Catalog(NpgsqlConnection connection,PreviewData data,InputFrame frame,PortfolioRiskCatalogRequest body,CancellationToken ct)
    {
        var pricing=await SelectedPricingPolicy(connection,body,ct);
        var (portfolio,_,_)=await PreparePortfolio(connection,data,frame,body.BookIds,body.PortfolioIds,pricing,ct,tradeIds:body.TradeIds);
        var markets=portfolio.Markets.Select(m=>m.Data).ToImmutableArray();
        var available=portfolio.Markets.SelectMany(m=>m.Data.Model.QuoteFactors(m.Snapshot)).ToImmutableArray();
        var axes=CurveRiskAxes.Catalog(portfolio,ct);
        var held=CurveRiskAxes.Held(portfolio,axes,ct);
        var defaults=await CurveShockSizing.Offers(database,connection,portfolio,frame.At,axes,ct);
        var targets=axes.Select(a=>Target(markets,a,defaults[a.Id])).Concat(axes.Where(a=>a.Target is ParallelCurveTarget).Select(a=>
            (object)new{id=a.Id+":bucket",label=a.Label.Replace("all retained contracts","delivery bucket",StringComparison.Ordinal)
                    .Replace("all retained outputs","delivery bucket",StringComparison.Ordinal),
                coordinate=CurveRiskAxes.Coordinate(a.Coordinate),kind="delivery_bucket",unit=Unit(markets,a.Unit),priceUnit=PriceUnitReference(a.Unit),
                factor=new CurveRiskAxisRequest(CurveRiskAxes.Coordinate(a.Coordinate),new("delivery_bucket",a.Target.Curve,
                    Convention:DeliveryBucketCurveTarget.WholeDelivery)),shockDefault=defaults[a.Id]})).ToArray();
        var volSurfaceTargets=await VolSurfaceTargets(connection,portfolio,markets,frame.At,ct);
        var volatilityDynamicsChoices=pricing.FuturesOptions?.ScenarioPolicy==FuturesOptionPricing.SurfaceBoundScenarioPolicy&&volSurfaceTargets.Length>0
            ?new object[]{
                new{id=VolSurfaceDynamics.StickyStrike,label="Sticky strike (v1)"},
                new{id=VolSurfaceDynamics.StickyMoneynessModel,label="Sticky moneyness (model v1)"}}
            :Array.Empty<object>();
        return new{context=portfolio.Context,snapshotId=frame.Id,factors=portfolio.Factors.Select(f=>Factor(markets,CurveRiskAxes.Quote(portfolio,f,ct))),
            availableFactors=available.Select(f=>Factor(markets,CurveRiskAxes.Quote(portfolio,f,ct))),scenarioTargets=targets,
            volSurfaceTargets,
            volatilityDynamicsChoices,
            volatilityBumpConventions=new{absolute=ConnectedVolatilityBump.AbsoluteConvention,relative=ConnectedVolatilityBump.RelativeConvention},
            volatilityStressConventions=new{absolute=VolatilityShift.ParentAdditive,relative=VolatilityShift.ParentMultiplicative},
            heldContractTargets=held.Contracts,heldCurveTargets=held.Curves,
            heldContractsWithoutTarget=held.ContractsWithoutTarget,heldCurvesWithoutTarget=held.CurvesWithoutTarget,
            books=portfolio.Positions.GroupBy(p=>p.BookId).Select(g=>new{bookId=g.Key}),excludedPositions=portfolio.Excluded,
            measures=portfolio.Positions.Select(p=>p.Measure).Distinct().Order().Select(m=>new{measure=m,measureLabel=MeasureLabel(m)}),
            bumpConvention=ConnectedRiskBump.Convention,stressConvention=CurveShift.ParentAdditive,convention=Convention,
            numericalPolicy=RiskEngine.ExactNumericalPolicy,pricingPolicy=pricing,
            history=HistoryCapabilities(portfolio),limits=Limits,
            parametric=ParametricCapabilities(),historical=HistoricalCapabilities(),monteCarlo=MonteCarloCapabilities(portfolio),
            volatilityInputs=portfolio.Markets.SelectMany(m=>m.Connected.UnitContracts).SelectMany(c=>c.Volatility).Distinct().OrderBy(v=>v.Id),
            joint=new{convention=PortfolioJointRiskRequest.Version1,volatilityShiftConvention=VolatilityShift.ParentAdditive,
                relativeVolatilityShiftConvention=VolatilityShift.ParentMultiplicative,
                scenarioConvention=ConnectedRiskScenarioSet.Independent,bumpConvention=ConnectedRiskBump.Convention,shiftConvention=CurveShift.ParentAdditive,
                derivativeConvention=ConnectedFiniteDifferenceRequest.HalfNominalDouble,maxScenarios=PortfolioJointRisk.MaxScenarios,
                maxShifts=PortfolioJointRisk.MaxShifts,maxAxes=RiskEngine.MaxSensitivityAxes,maxMixed=RiskEngine.MaxMixedSensitivities,
                maxResultValues=RiskEngine.MaxJointResultValues,maxOptionTreeNodes=PortfolioJointCalculation.MaximumOptionTreeNodes}};
    }

    private async Task<object[]> VolSurfaceTargets(NpgsqlConnection connection,PortfolioValuation.Prepared portfolio,
        ImmutableArray<PreviewData> markets,DateTimeOffset asOf,CancellationToken ct)
    {
        if(portfolio.VolSurfaceBindings.IsEmpty)return [];
        var catalog=database.Manifest.CatalogId;
        var contextId=portfolio.Context.ContextId!.Value;
        var owners=portfolio.VolSurfaceBindings.Select(b=>new VolSurfaceShockOwner(catalog,b.DefinitionId,b.DefinitionVersion)).Distinct().ToImmutableArray();
        var shockStates=await VolSurfaceShockDefaultStore.ReadActive(connection,catalog,contextId,asOf,owners,ct);
        var shocksByDef=shockStates.ToDictionary(s=>(s.Owner.DefinitionId,s.Owner.Version),s=>s.Selected);
        var rawDefs=await LifecycleNative.Read(connection,"SELECT security.read_vol_surface_definitions($1,$2::uuid)::text",ct,catalog,contextId);
        var defsByKey=new Dictionary<(Guid Id,int Version),(string Code,string Name,string? TransportWingRule)>();
        foreach(var item in rawDefs.EnumerateArray())
            if(item.Text("state")=="published")
                defsByKey[(item.Id("id"),item.GetProperty("version").GetInt32())]=(item.Text("code"),item.Text("name"),
                    item.TryGetProperty("transportWingRule",out var rule)&&rule.ValueKind==JsonValueKind.String?rule.GetString():null);
        var activeCounts=portfolio.Markets.SelectMany(m=>m.Connected.UnitContracts).SelectMany(c=>c.Volatility)
            .Where(v=>v.SurfaceId is not null).GroupBy(v=>v.SurfaceId!.Value).ToDictionary(g=>g.Key,g=>g.Count());
        return [..portfolio.VolSurfaceBindings.Select(pin=>
        {
            var target=PortfolioVolSurfaceTarget.FromPin(pin);
            var productName=OptionProductName(markets,pin.Product);
            defsByKey.TryGetValue((pin.DefinitionId,pin.DefinitionVersion),out var def);
            shocksByDef.TryGetValue((pin.DefinitionId,pin.DefinitionVersion),out var active);
            return (object)new
            {
                id=target.Id,
                label=$"{productName} ({pin.Product.Code})",
                target=target.Request,
                surfaceRevisionId=pin.SurfaceRevisionId,
                bindingId=pin.BindingId,
                bindingRevision=pin.BindingRevision,
                productCode=pin.Product.Code,
                productName,
                definitionId=pin.DefinitionId,
                definitionVersion=pin.DefinitionVersion,
                definitionCode=def.Code??pin.Product.Code,
                definitionName=def.Name??pin.Product.Code,
                transportWingRule=def.TransportWingRule,
                model=pin.Model,
                solverPolicy=pin.SolverPolicy,
                activeSeriesCount=activeCounts.GetValueOrDefault(pin.SurfaceRevisionId),
                shockDefault=active is null?null:new{id=active.Id,revision=active.Revision,basis=active.Default.Basis,amount=active.Default.Amount}
            };
        })];
    }

    // The held targets a preset shocks in the books (blotter-desk.md, Risk report inline), as the catalog offers them and in its
    // order: each with its exact price unit and that unit's label.
    internal async Task<ImmutableArray<(PortfolioRiskAxis Axis,string Unit)>> Held(NpgsqlConnection connection,PreviewData data,InputFrame frame,
        ImmutableArray<Guid> bookIds,bool curves,CancellationToken ct)
    {
        var (portfolio,_,_)=await PreparePortfolio(connection,data,frame,bookIds,[],PricingPolicy,ct);
        var axes=CurveRiskAxes.Catalog(portfolio,ct);var held=CurveRiskAxes.Held(portfolio,axes,ct);
        var markets=portfolio.Markets.Select(m=>m.Data).ToImmutableArray();
        var chosen=(curves?held.Curves:held.Contracts).ToHashSet(StringComparer.Ordinal);
        return [..axes.Where(a=>chosen.Contains(a.Id)).Select(a=>(a,Unit(markets,a.Unit)))];
    }
    // A request for the books that bumps each factor under the conventions and policies the catalog states.
    internal static PortfolioRiskRequest Request(FuturesReadRequest context,ImmutableArray<Guid> bookIds,IEnumerable<(CurveRiskAxisRequest Factor,ExactDecimal Size)> bumps)=>
        new(context,bookIds,[],[..bumps.Select(b=>new CurveBumpRequest(b.Factor,b.Size.ToString(),ConnectedRiskBump.Convention))],
            Convention,RiskEngine.ExactNumericalPolicy,PricingPolicy,Stress:[]);

    // A queued run retains its connected graphs, the positions its submission left out (D220), and any pinned volatility surfaces,
    // preparing exactly the positions and revisions its submission admitted.
    internal readonly record struct RetainedRun(ImmutableArray<ConnectedMarketEvidence> Graphs,ImmutableArray<ExcludedPosition> Excluded,
        ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? WorkerVolSurfaces=null);
    private async Task<(PortfolioValuation.Prepared Portfolio,ImmutableArray<Guid> BookIds,ImmutableArray<JsonElement> Books)> PreparePortfolio(
        NpgsqlConnection connection,PreviewData data,InputFrame frame,ImmutableArray<Guid> bookIds,ImmutableArray<Guid> portfolioIds,
        PortfolioValuationPolicy policy,CancellationToken ct,ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental=default,RetainedRun? retained=null,
        ImmutableArray<Guid>? tradeIds=null,string? volatilityDynamics=null)
    {
        PortfolioValuation.ValidatePolicy(policy);
        if(policy.FuturesOptions?.Physical is not null)await FuturesOptionPhysicalPermissionAdmission.Capture(connection,database,ct);
        if(frame.ContextId is not {} contextId||bookIds.IsDefault||portfolioIds.IsDefault)
            throw new MarketDataException("risk_context","Select the shared financial context and explicit book and portfolio scopes.");
        var context=(await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection,contextId,ct)).Context;
        var books=await BookScope.Read(connection,database.Manifest.CatalogId,ct);
        var selected=BookScope.Select(books,bookIds,portfolioIds).Select(b=>b.Id("id")).Order().ToImmutableArray();
        if(selected.IsEmpty)throw new MarketDataException("risk_position","Select visible books before running risk.");
        var trades=await RiskTradeScope.Resolve(connection,database.Manifest.CatalogId,selected,tradeIds,ct);
        var valuation=new PortfolioValuation(database);var snapshot=data.Snapshot(frame);
        var portfolio=retained is {} run?
            await valuation.Prepare(connection,data,frame,snapshot,context,selected,policy,supplemental,run.Excluded,ct,run.Graphs,selection:trades,workerVolSurfaces:run.WorkerVolSurfaces,volatilityDynamics:volatilityDynamics):
            await valuation.PrepareValued(connection,data,frame,snapshot,context,selected,policy,supplemental,ct,trades,volatilityDynamics);
        return (portfolio,selected,books);
    }

    internal static string? EffectiveVolatilityDynamics(Prepared prepared)=>
        prepared.Portfolio.Options is null?null:
        prepared.Request.VolatilityDynamics??(prepared.Portfolio.Policy.FuturesOptions?.ScenarioPolicy==FuturesOptionPricing.SurfaceBoundScenarioPolicy
            ?VolSurfaceDynamics.StickyStrike:null);

    public async Task<object> Calculate(NpgsqlConnection connection,PreviewData data,InputFrame frame,PortfolioRiskRequest body,CancellationToken ct)
        =>Calculate(await Prepare(connection,data,frame,body,ct),ct);

    internal async Task<Prepared> Prepare(NpgsqlConnection connection,PreviewData data,InputFrame frame,PortfolioRiskRequest body,CancellationToken ct,
        ImmutableArray<(PreviewData Data,InputFrame Frame)> supplemental=default,RetainedRun? retained=null,
        RetainedFactorHistory? historyPlan=null,ImmutableArray<RiskHistoryObservation> historyEvidence=default,bool retainedReport=false)
    {
        VolSurfaceDynamics.ValidateOptional(body.VolatilityDynamics);
        if(body.VolatilityDynamics is not null&&(body.PricingPolicy?.FuturesOptions?.ScenarioPolicy!=FuturesOptionPricing.SurfaceBoundScenarioPolicy||
            body.Parametric is not null||body.Historical is not null||body.MonteCarlo is not null||body.Economic is not null))
            throw new MarketDataException("vol_dynamics_policy",VolSurfaceBindingStore.Refusal("vol_dynamics_policy"));
        if(body.Economic is {} economic)
            return await PrepareEconomic(connection,data,frame,body,economic,ct,supplemental,retained,historyPlan,historyEvidence);
        foreach(var policyHistory in new[]{body.Parametric?.History,body.Historical?.History,body.MonteCarlo?.History})
            if(policyHistory is not null)RiskPricingPolicies.RequireScopePolicy(policyHistory.Scope,policyHistory.PricingPolicy);
        var detail=body.Detail switch{null or "holdings"=>RiskDetail.Holdings,"books"=>RiskDetail.Books,
            _=>throw new MarketDataException("risk_detail","Choose holdings or books for the result detail.")};
        var rawVolBumps=body.VolatilityBumps is {IsDefault:false} vb?vb:ImmutableArray<VolSurfaceBumpRequest>.Empty;
        var rawVolStress=body.VolatilityStress is {IsDefault:false} vs?vs:ImmutableArray<VolSurfaceShiftRequest>.Empty;
        if(body.MonteCarlo is {} simulationRequest)ValidateMonteCarlo(body,simulationRequest);
        if(body.Historical is {} historicalRequest)ValidateHistorical(body,historicalRequest);
        if(body.Joint is {} jointRequest)PortfolioJointRisk.Validate(jointRequest);
        if(body.Parametric is {} statistical)ValidateParametric(body,statistical);
        var maxBumps=detail==RiskDetail.Books?MaxBooksBumps:MaxHoldingsBumps;
        var totalRawBumps=(body.Bumps.IsDefault?0:body.Bumps.Length)+rawVolBumps.Length;
        if(body.Convention!=Convention||body.NumericalPolicy!=RiskEngine.ExactNumericalPolicy||body.Bumps.IsDefault||
            (body.Joint is null?body.Parametric is null&&body.Historical is null&&body.MonteCarlo is null&&totalRawBumps==0||totalRawBumps>maxBumps
                :!body.Bumps.IsEmpty||!rawVolBumps.IsEmpty)||
            body.Bumps.Any(b=>b is null)||rawVolBumps.Any(b=>b is null))
            throw new MarketDataException("risk_convention","Select the supported portfolio convention, exact numerical policy and bounded explicit curve-coordinate or volatility-surface bumps.");
        var rawStressCount=(body.Stress.IsDefault?0:body.Stress.Length)+rawVolStress.Length;
        if(rawStressCount>MaxStress||(!body.Stress.IsDefault&&body.Stress.Any(s=>s is null))||rawVolStress.Any(s=>s is null))
            throw new MarketDataException("risk_stress","Select at most sixteen explicit parent-relative curve or volatility-surface shifts.");
        if((!rawVolBumps.IsEmpty||!rawVolStress.IsEmpty)&&body.PricingPolicy?.FuturesOptions?.ScenarioPolicy!=FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            throw new MarketDataException("vol_surface_shock_policy",VolSurfaceBindingStore.Refusal("vol_surface_shock_policy"));
        var (portfolio,bookIds,books)=await PreparePortfolio(connection,data,frame,body.BookIds,body.PortfolioIds,body.PricingPolicy!,ct,supplemental,retained,body.TradeIds,body.VolatilityDynamics);
        RequireStaticMethod(body,portfolio.Markets.SelectMany(m=>m.Connected.UnitContracts));
        AlignedFactorHistory? history=null;
        if(body.Parametric is {} parametric)
        {
            if(!BookScope.Select(books,parametric.History.Scope.BookIds,parametric.History.Scope.PortfolioIds).Select(b=>b.Id("id")).Order().SequenceEqual(bookIds))
                throw new MarketDataException("risk_parametric_scope","History and current holdings must use exactly the same book scope.");
            history=historyPlan is null?await BuildHistory(connection,portfolio,frame,parametric.History,ct,statistical:true):
                await ReplayHistory(connection,portfolio,frame,parametric.History,historyPlan,historyEvidence,ct);
            var selected=ParametricBumps(portfolio,history,parametric.FiniteDifference,ct);
            if(!body.Bumps.IsEmpty&&JsonSerializer.Serialize(body.Bumps,RiskJobs.Json)!=JsonSerializer.Serialize(selected,RiskJobs.Json))
                throw new MarketDataException("risk_parametric_delta","A parametric request must shock its complete captured dated-factor universe in native coordinates.");
            body=body with{Bumps=selected};
        }
        else if(body.MonteCarlo is {} simulation)
        {
            if(!BookScope.Select(books,simulation.History.Scope.BookIds,simulation.History.Scope.PortfolioIds).Select(b=>b.Id("id")).Order().SequenceEqual(bookIds))
                throw new MarketDataException("risk_monte_carlo_scope","Calibration and current holdings must use the same complete book scope.");
            history=historyPlan is null?await BuildHistory(connection,portfolio,frame,simulation.History,ct,statistical:true):
                await ReplayHistory(connection,portfolio,frame,simulation.History,historyPlan,historyEvidence,ct);
            RequireMonteCarloWork(portfolio,history,simulation);
        }
        else if(body.Historical is {} historical)
        {
            if(!BookScope.Select(books,historical.History.Scope.BookIds,historical.History.Scope.PortfolioIds).Select(b=>b.Id("id")).Order().SequenceEqual(bookIds))
                throw new MarketDataException("risk_historical_scope","Historical samples and current holdings must have exactly the same book scope.");
            HistoricalRisk.Admit(portfolio.Factors.Length,0);
            history=historyPlan is null?await BuildHistory(connection,portfolio,frame,historical.History,ct):
                await ReplayHistory(connection,portfolio,frame,historical.History,historyPlan,historyEvidence,ct,historical:true);
        }
        else if(historyPlan is not null)throw new MarketDataException("risk_parametric_history","Only a statistical job may carry a retained calibration history.");
        var bumps=body.Bumps.Select(b=>
        {
            var axis=CurveRiskAxes.Resolve(portfolio,b.Factor,ct);var size=ExactDecimal.Parse(b.Size??"");
            if(b.Convention!=ConnectedRiskBump.Convention||size.CompareTo(default)<=0)
                throw new MarketDataException("risk_bump","Choose the explicit symmetric convention and a positive absolute bump.");
            return new PortfolioCurveBump(axis,size);
        }).ToImmutableArray();
        if(bumps.Select(b=>b.Axis.Id).Distinct().Count()!=bumps.Length)
            throw new MarketDataException("risk_bump","Select each exact factor once per risk run.");
        var stress=(body.Stress.IsDefault?ImmutableArray<CurveShiftRequest>.Empty:body.Stress).Select(s=>
        {
            var axis=CurveRiskAxes.Resolve(portfolio,s.Factor,ct);var size=ExactDecimal.Parse(s.Size??"");
            if(s.Convention!=CurveShift.ParentAdditive||size==default)
                throw new MarketDataException("risk_stress","Choose the explicit additive convention and a nonzero signed shift.");
            return new PortfolioCurveShift(axis,size);
        }).ToImmutableArray();
        var boundByKey=portfolio.VolSurfaceBindings.ToDictionary(b=>(b.DefinitionRevisionId,b.Product),PortfolioVolSurfaceTarget.FromPin);
        PortfolioVolSurfaceTarget ResolveVolTarget(VolSurfaceShockTargetRequest? target)
        {
            if(target is null||target.DefinitionRevisionId==Guid.Empty||target.Product is null)
                throw new MarketDataException("risk_factor","Select an exact bound volatility surface target.");
            var product=VolSurfaceBindingStore.NormalizeProduct(target.Product);
            return boundByKey.TryGetValue((target.DefinitionRevisionId,product),out var resolved)?resolved:
                throw new MarketDataException("risk_factor","The selected volatility surface target is not a bound volatility surface in this portfolio scope.");
        }
        var one=ExactDecimal.Parse("1");var negOne=ExactDecimal.Parse("-1");
        var volBumps=rawVolBumps.Select(b=>
        {
            var target=ResolveVolTarget(b.Target);var size=ExactDecimal.Parse(b.Size??"");
            if(size.CompareTo(default)<=0||size.CompareTo(one)>=0||
                !(b.Basis==VolSurfaceShockDefault.Absolute&&b.Convention==ConnectedVolatilityBump.AbsoluteConvention||
                  b.Basis==VolSurfaceShockDefault.Relative&&b.Convention==ConnectedVolatilityBump.RelativeConvention))
                throw new MarketDataException("risk_bump","Choose a positive volatility bump below 1 with matching absolute or relative symmetric convention.");
            return new PortfolioVolSurfaceBump(target,b.Basis,size,b.Convention);
        }).ToImmutableArray();
        if(volBumps.Select(b=>b.Id).Distinct(StringComparer.Ordinal).Count()!=volBumps.Length)
            throw new MarketDataException("risk_bump","Select each bound volatility surface at most once per shock basis.");
        var volStress=rawVolStress.Select(s=>
        {
            var target=ResolveVolTarget(s.Target);var size=ExactDecimal.Parse(s.Size??"");
            if(size==default||!(s.Convention==VolatilityShift.ParentAdditive||s.Convention==VolatilityShift.ParentMultiplicative&&size.CompareTo(negOne)>0))
                throw new MarketDataException("risk_stress","Choose a nonzero additive or multiplicative (> -1) volatility surface shift.");
            return new PortfolioVolSurfaceShift(target,size,s.Convention);
        }).ToImmutableArray();
        // A parametric request sizes its own bumps in trading ticks; the refusal is the bump report's.
        if(body.Parametric is null)
        {
            if(!bumps.IsEmpty)RequireTwoPriceSteps(portfolio,bumps,stress,volStress,ct);
            else if(!stress.IsEmpty||!volStress.IsEmpty)ValidateStressLayers(portfolio,stress,volStress,ct);
        }
        var historicalAxes=body.Historical is null&&body.MonteCarlo is null?ImmutableArray<PortfolioRiskAxis>.Empty:
            history!.Columns.Select(c=>CurveRiskAxes.Quote(portfolio,c.Mapping.Factor,ct)).ToImmutableArray();
        if(body.Historical is {} historicalSpec)
        {
            var factors=historicalAxes.Select(axis=>axis.Request).ToImmutableArray();
            if(!historicalSpec.Factors.IsDefault&&JsonSerializer.Serialize(historicalSpec.Factors,RiskJobs.Json)!=JsonSerializer.Serialize(factors,RiskJobs.Json))
                throw new MarketDataException("risk_historical_scope","Historical repricing must retain every captured native factor exactly once in history-column order.");
            body=body with{Historical=historicalSpec with{Factors=factors}};
        }
        MonteCarloGeneration? generation=null;
        if(body.MonteCarlo is {} completeSimulation)
        {
            var factors=historicalAxes.Select(axis=>axis.Request).ToImmutableArray();
            if(!completeSimulation.Factors.IsDefault&&JsonSerializer.Serialize(completeSimulation.Factors,RiskJobs.Json)!=JsonSerializer.Serialize(factors,RiskJobs.Json))
                throw new MarketDataException("risk_monte_carlo_scope","Monte Carlo must retain every captured factor exactly once in calibration-column order.");
            body=body with{MonteCarlo=completeSimulation with{Factors=factors}};
            generation=MonteCarloRisk.Generate(history!,completeSimulation.Policy,cancellation:ct);
            RiskReportEncoding.RequireSize(new{history,generation},retainedReport?RiskReportEncoding.MaximumBytes:30_000_000,ct);
        }
        var joint=generation is not null?ResolveMonteCarlo(generation,historicalAxes,ct):body.Historical is not null?ResolveHistorical(portfolio,history!,historicalAxes,ct):body.Joint is null?null:PortfolioJointRisk.Resolve(portfolio,body.Joint,ct,stress,volStress);
        var comparisonBumps=ImmutableArray<PortfolioCurveBump>.Empty;
        if(body.Historical is {} completeHistorical)
        {
            RequireHistoricalWork(portfolio,history!,completeHistorical);
            if(completeHistorical.Comparison is {} comparison)
                comparisonBumps=ParametricBumps(portfolio,history!,comparison.FiniteDifference,ct).Select(b=>
                    new PortfolioCurveBump(CurveRiskAxes.Resolve(portfolio,b.Factor,ct),ExactDecimal.Parse(b.Size))).ToImmutableArray();
        }
        else if(body.MonteCarlo is null) // Simulation work was admitted before generation.
        {
            if(body.Parametric is not null)RequireParametricWork(portfolio,bumps);
            else if(joint is null)PortfolioValuation.RequireWork(portfolio,bumps,volBumps);
            else PortfolioJointCalculation.RequireWork(portfolio,joint,detail);
        }
        var canonical=body with{
            Bumps=bumps.Select(b=>new CurveBumpRequest(b.Axis.Request,b.Size.ToString(),ConnectedRiskBump.Convention)).ToImmutableArray(),
            Stress=stress.Select(s=>new CurveShiftRequest(s.Axis.Request,s.Size.ToString(),CurveShift.ParentAdditive)).ToImmutableArray(),
            VolatilityBumps=volBumps.IsEmpty?null:volBumps.Select(b=>new VolSurfaceBumpRequest(b.Target.Request,b.Basis,b.Size.ToString(),b.Convention)).ToImmutableArray(),
            VolatilityStress=volStress.IsEmpty?null:volStress.Select(s=>new VolSurfaceShiftRequest(s.Target.Request,s.Size.ToString(),s.Convention)).ToImmutableArray(),
            Joint=body.Historical is null&&body.MonteCarlo is null?joint?.Request:null};
        return new(canonical,detail,bookIds,books,portfolio,bumps,stress,
            portfolio.Markets.Select(m=>(m.Data,m.Frame)).Concat(portfolio.OptionSourceMarkets)
                .Where(m=>m.Data.DefinitionRevision!=data.DefinitionRevision).ToImmutableArray())
            {Joint=joint,History=history,Simulation=generation,HistoricalAxes=historicalAxes,HistoricalComparisonBumps=comparisonBumps,
             VolatilityBumps=volBumps,VolatilityStress=volStress,RetainedReport=retainedReport};
    }

    internal static object Calculate(Prepared prepared,CancellationToken ct)
    {
        if(prepared.Request.Economic is not null)return CalculateEconomic(prepared,ct);
        RequireStaticMethod(prepared.Request,prepared.Portfolio.Markets.SelectMany(m=>m.Connected.UnitContracts));
        if(prepared.Request.MonteCarlo is not null)return CalculateMonteCarlo(prepared,ct);
        if(prepared.Request.Historical is not null)return CalculateHistorical(prepared,ct);
        if(prepared.Request.Parametric is not null)return CalculateParametric(prepared,ct);
        if(prepared.Joint is not null)return CalculateJoint(prepared,ct);
        var trees=prepared.Portfolio.Options?.TreePrices??0;
        var run=PortfolioValuation.Calculate(prepared.Portfolio,prepared.Bumps,prepared.Stress,prepared.VolatilityBumps,prepared.VolatilityStress,prepared.Detail,ct);
        return PresentSensitivity(prepared,run,trees);
    }
    private static object PresentSensitivity(Prepared prepared,PortfolioValuationResult run,int trees)
    {
        var optionWork=prepared.Portfolio.OptionWork is {} work?work with{ScenarioTreePrices=prepared.Portfolio.Options!.TreePrices-trees}:null;
        var dynamics=EffectiveVolatilityDynamics(prepared);
        var markets=prepared.Portfolio.Markets.Select(m=>m.Data).ToImmutableArray();
        var positions=run.Positions.ToDictionary(p=>(p.Owner,p.BindingId));
        string Book(Guid id)=>prepared.Books.Single(b=>b.Id("id")==id).Text("name");
        object Amounts(ExactDealRiskValues value,Func<ExactMoney,string> format)=>new{
            @base=format(value.Base),up=format(value.Up),down=format(value.Down),upPnl=format(value.UpPnl),downPnl=format(value.DownPnl),
            delta=format(value.Delta.Value),gamma=format(value.Gamma.Value)};
        object Values(ExactDealRiskValues v)=>new{
            @base=v.Base.ToExactString(),up=v.Up.ToExactString(),down=v.Down.ToExactString(),upPnl=v.UpPnl.ToExactString(),downPnl=v.DownPnl.ToExactString(),
            delta=v.Delta.Value.ToExactString(),gamma=v.Gamma.Value.ToExactString(),display=Amounts(v,Displayed),
            currency=Currency(markets,v.Base.Currency),currencyReference=v.Base.Currency,
            deltaUnit=$"{Currency(markets,v.Base.Currency)} / ({Unit(markets,v.Delta.Unit.Factor)})",
            gammaUnit=$"{Currency(markets,v.Base.Currency)} / ({Unit(markets,v.Gamma.Unit.Factor)})²"};
        object VolValues(ExactVolatilityRiskValues v,string basis)
        {
            var ccy=Currency(markets,v.Base.Currency);
            return basis==VolSurfaceShockDefault.Relative
                ?new{
                    @base=v.Base.ToExactString(),up=v.Up.ToExactString(),down=v.Down.ToExactString(),upPnl=v.UpPnl.ToExactString(),downPnl=v.DownPnl.ToExactString(),
                    relativeVega=v.Sensitivity.Value.ToExactString(),
                    display=new{@base=Displayed(v.Base),up=Displayed(v.Up),down=Displayed(v.Down),upPnl=Displayed(v.UpPnl),downPnl=Displayed(v.DownPnl),relativeVega=Displayed(v.Sensitivity.Value)},
                    currency=ccy,currencyReference=v.Base.Currency,relativeVegaUnit=$"{ccy} / 1% vol"}
                :new{
                    @base=v.Base.ToExactString(),up=v.Up.ToExactString(),down=v.Down.ToExactString(),upPnl=v.UpPnl.ToExactString(),downPnl=v.DownPnl.ToExactString(),
                    vega=v.Sensitivity.Value.ToExactString(),
                    display=new{@base=Displayed(v.Base),up=Displayed(v.Up),down=Displayed(v.Down),upPnl=Displayed(v.UpPnl),downPnl=Displayed(v.DownPnl),vega=Displayed(v.Sensitivity.Value)},
                    currency=ccy,currencyReference=v.Base.Currency,vegaUnit=$"{ccy} / vol pt"};
        }
        return new{run.UnassessedDays,run.Incomplete,detail=run.Detail.ToString(),tradeIds=prepared.Request.TradeIds,convention=Convention,numericalPolicy=RiskEngine.ExactNumericalPolicy,
            engineVersion=RiskJobs.EngineVersion,displayPolicy=new{implementation="risk_decimal_display_v1",decimalPlaces=12,tieRule="to_even"},
            run.Work,run.SnapshotId,run.ConnectedScenarios,scenario=Scenario(prepared),heldInstruments=run.Positions.Select(p=>(p.DefinitionRevisionId,p.InstrumentId)).Distinct().Count(),
            excludedPositions=prepared.Portfolio.Excluded,
            // Options: each series' calibration receipt, the policy that holds it in every scenario, and how many held positions are in the intrinsic mode.
            scenarioPolicy=prepared.Portfolio.Options is null?null:prepared.Portfolio.Policy.FuturesOptions!.ScenarioPolicy,
            volatilityDynamics=dynamics,
            deltaMeasure=dynamics is null?null:VolSurfaceDynamics.DeltaMeasure(dynamics),
            gammaMeasure=dynamics is null?null:VolSurfaceDynamics.GammaMeasure(dynamics),
            optionCalibrations=prepared.Portfolio.OptionCalibrations,optionWork,
            fallbackPositions=prepared.Portfolio.OptionModes.Values.Count(OpenEtrm.MarketData.Options.ImpliedVolatility.IsFallback),
            projectionPolicies=ProjectionPolicyReceipts.For(run.ModelContracts),
            ppaMeasures=run.PpaMeasures,inputs=new{pricingPolicy=run.Policy,ppaReceipts=run.PpaReceipts.Select(PpaPortfolio.Receipt),markets=prepared.Portfolio.Markets.Select(m=>new{definitions=m.Snapshot.Definitions,
                snapshotId=m.Snapshot.Id,m.Snapshot.ValuationAt,m.Snapshot.MarketCutoff,curveNumericalPolicy=CurveModel.NumericalPolicy,
                selectionPolicy=m.Snapshot.SelectionPolicy.ToString(),observations=m.Snapshot.Selections.Select(s=>new{s.Input,s.Observation.Key,
                    s.Observation.Series,s.Observation.Source,role=s.Observation.Role.ToString(),state=s.Observation.State.ToString(),
                    s.Observation.ObservedAt,value=s.Observation.Value.ToString()})}),positions=run.Positions,discountInputs=DiscountEvidenceProjection.Create(run.DiscountInputs,"risk_discount_evidence"),instantDiscountInputs=DiscountEvidenceProjection.CreateInstant(run.InstantDiscountInputs,"risk_discount_evidence"),connectedMarkets=prepared.Portfolio.ConnectedMarkets},
            modelContracts=run.ModelContracts.Select(c=>new{c.Id,c.ModelVersion,c.Dependencies,c.Quantity,c.Currency,c.ScheduleIdentity,c.SettlementProjections}),
            factors=prepared.Bumps.Select(b=>new{
                factor=Factor(markets,run.Factors.Single(f=>f.Axis.Id==b.Axis.Id).Axis),
                bump=b.Size.ToString(),bumpConvention=ConnectedRiskBump.Convention,
                totals=run.Risk.Where(r=>r.Factor==b.Axis.Id).Select(r=>new{unassessedDays=run.Totals.Single(t=>t.Measure==r.Measure&&t.BookId==r.BookId&&t.Value.Currency==r.Currency).UnassessedDays,incomplete=run.Totals.Single(t=>t.Measure==r.Measure&&t.BookId==r.BookId&&t.Value.Currency==r.Currency).Incomplete,r.Measure,measureLabel=MeasureLabel(r.Measure),r.BookId,book=Book(r.BookId),
                    values=Values(new(run.Totals.Single(t=>t.Measure==r.Measure&&t.BookId==r.BookId&&t.Value.Currency==r.Currency).Value,
                        r.Up,r.Down,r.UpPnl,r.DownPnl,r.Delta,r.Gamma))}),
                positions=run.HoldingRisk.Where(r=>r.Factor==b.Axis.Id).Select(r=>
                {
                    var p=r.Position;var evidence=positions[(p.Owner,p.BindingId)];
                    var position=JsonSerializer.SerializeToNode(new{p.UnassessedDays,p.Incomplete,p.Owner,p.TradeId,p.BindingId,p.BookId,book=Book(p.BookId),p.ValuationId,evidence.TradeReference,
                        evidence.InstrumentReference,evidence.InstrumentType,r.Measure,measureLabel=MeasureLabel(r.Measure),values=Values(p.Values)},RiskJobs.Json)!.AsObject();
                    // A started-delivery gas position reports its named components, which sum to its values, under the same scenarios.
                    if(!p.Components.IsEmpty)position["components"]=JsonSerializer.SerializeToNode(p.Components.ToDictionary(c=>c.Name,c=>new{
                        @base=c.Base.ToExactString(),up=c.Up.ToExactString(),down=c.Down.ToExactString()}),RiskJobs.Json);
                    if(!p.Entries.IsEmpty)position["entries"]=JsonSerializer.SerializeToNode(p.Entries.Select(e=>new{
                        e.Slot,e.UnassessedDays,e.Incomplete,e.MissingAssessments,e.UpMissingAssessments,e.DownMissingAssessments,@base=e.Base.ToExactString(),up=e.Up.ToExactString(),down=e.Down.ToExactString()}),RiskJobs.Json);
                    if(p.QuantitySwing is {} swing)
                        position["swingRights"]=JsonSerializer.SerializeToNode(new{@base=new[]{SwingRightReport.FromValue(swing.Base)},
                            up=new[]{SwingRightReport.FromValue(swing.Up)},down=new[]{SwingRightReport.FromValue(swing.Down)}},RiskJobs.Json);
                    if(p.GroupValues is {} groups)
                        position["groups"]=JsonSerializer.SerializeToNode(new{@base=groups.Base.Select(ExerciseGroupReport.FromValue),
                            up=groups.Up.Select(ExerciseGroupReport.FromValue),down=groups.Down.Select(ExerciseGroupReport.FromValue)},RiskJobs.Json);
                    if(!p.ExerciseGroups.IsEmpty)
                        position["exerciseContributions"]=JsonSerializer.SerializeToNode(p.ExerciseGroups.Select(g=>new{
                            g.Group.Right,g.Group.From,g.Group.To,@base=g.Base.ToExactString(),up=g.Up.ToExactString(),down=g.Down.ToExactString()}),RiskJobs.Json);
                    // An option position states the calibration mode it was valued in; no other position has one.
                    if(prepared.Portfolio.OptionModes.TryGetValue((p.TradeId,p.BindingId),out var mode))position["calibrationMode"]=mode;
                    return position;
                })}),
            volatilityFactors=prepared.VolatilityBumps.Select(b=>
            {
                var productName=OptionProductName(markets,b.Target.Product);
                return new{
                    id=b.Id,
                    label=$"{productName} ({b.Target.Product.Code})",
                    target=b.Target.Request,
                    surfaceRevisionId=b.Target.SurfaceRevisionId,
                    productCode=b.Target.Product.Code,
                    productName,
                    basis=b.Basis,
                    measure=b.Measure,
                    bump=b.Size.ToString(),
                    bumpConvention=b.Convention,
                    totals=run.VolatilityRisk.Where(r=>r.Factor==b.Id).Select(r=>
                    {
                        var total=run.Totals.Single(t=>t.Measure==r.Measure&&t.BookId==r.BookId&&t.Value.Currency==r.Currency);
                        return new{unassessedDays=total.UnassessedDays,incomplete=total.Incomplete,r.Measure,measureLabel=MeasureLabel(r.Measure),r.BookId,book=Book(r.BookId),
                            values=VolValues(new(total.Value,r.Up,r.Down,r.UpPnl,r.DownPnl,r.Sensitivity),b.Basis)};
                    }),
                    positions=run.VolatilityHoldingRisk.Where(r=>r.Factor==b.Id).Select(r=>
                    {
                        var p=r.Position;var evidence=positions[(p.Owner,p.BindingId)];
                        var position=JsonSerializer.SerializeToNode(new{p.UnassessedDays,p.Incomplete,p.Owner,p.TradeId,p.BindingId,p.BookId,book=Book(p.BookId),p.ValuationId,evidence.TradeReference,
                            evidence.InstrumentReference,evidence.InstrumentType,r.Measure,measureLabel=MeasureLabel(r.Measure),values=VolValues(p.Values,b.Basis)},RiskJobs.Json)!.AsObject();
                        if(prepared.Portfolio.OptionModes.TryGetValue((p.TradeId,p.BindingId),out var mode))position["calibrationMode"]=mode;
                        return position;
                    })};
            })};
    }

    private static string OptionProductName(ImmutableArray<PreviewData> markets,VolSurfaceProductRef product)
    {
        var market=markets.FirstOrDefault(m=>m.ReferenceRevision.CatalogId==product.ReferenceCatalogId&&m.ReferenceRevision.RevisionId==product.ReferenceRevisionId);
        if(market is not null&&market.References.TryGetValue("futures_option_products",out var rows)&&
            rows.FirstOrDefault(r=>r.Text("code")==product.Code) is {ValueKind:JsonValueKind.Object} found&&
            found.TryGetProperty("name",out var name)&&name.ValueKind==JsonValueKind.String)
            return name.GetString()!;
        return product.Code;
    }

    private static string Displayed(ExactMoney value)=>Display.FormatFraction(BigInteger.Parse(value.Numerator,CultureInfo.InvariantCulture),BigInteger.Parse(value.Denominator,CultureInfo.InvariantCulture));
    private static string MeasureLabel(string measure)=>measure switch{
        PortfolioValuation.FuturesMeasure=>"Futures execution P&L",PortfolioValuation.SwapMeasure=>"Present value",PortfolioValuation.PpaMeasure=>"Value excluding overdue cash",
        FuturesMarginPortfolio.Measure=>"Futures remaining value",
        CrudePositions.Measure=>"Crude contractual PV",LngPositions.Measure=>"LNG contractual PV",FuturesOptionPositions.Measure=>FuturesOptionPositions.MeasureLabel,
        OperatingPositions.Measure=>"Supplied operating-right PV",
        RecPositions.Measure=>"Certificate contractual PV",HeatRateCallPositions.Measure=>HeatRateCallPositions.MeasureLabel,GasStoragePositions.Measure=>GasStoragePositions.MeasureLabel,
        GasPositions.Measure=>"Gas contractual PV",GasPositions.LifecycleMeasure=>"Gas "+GasPositions.LifecycleLabel.ToLowerInvariant(),
        GasParkLoanTicket.Measure=>"Remaining scheduled plan PV",GasOwnedPortfolio.Measure=>"Independent gas holdings and cash PV",
        GasParkCustodyTicket.Measure=>GasParkCustodyTicketStore.MeasureLabel,
        GasTransportFinancialTicket.Measure=>GasTransportFinancialTicketStore.MeasureLabel,
        GasOwnedPortfolio.ProfileMeasure=>"Independent gas holdings and saved principal cash PV",
        _=>throw new MarketDataException("valuation_measure","The report requires an explicit valuation measure label.")};
    private static string Currency(ImmutableArray<PreviewData> markets,ReferenceKey key)=>Reference(markets,"currencies",key).Text("display_code");
    private static JsonElement Reference(ImmutableArray<PreviewData> markets,string table,ReferenceKey key)=>
        markets.First(m=>m.ReferenceRevision==key.Revision).References[table].Single(r=>r.Text("code")==key.Code);
    private static string Unit(ImmutableArray<PreviewData> markets,PriceUnit unit)
    {
        var quantity=Reference(markets,"quantity_specifications",unit.Quantity);
        var symbol=markets.First(m=>m.ReferenceRevision==unit.Quantity.Revision).References["units"].Single(u=>u.Text("code")==quantity.Text("unit_code")).Text("symbol");
        return Presentation.PriceUnitLabel.Format(unit,Currency(markets,unit.Currency),symbol);
    }
    private static object Target(ImmutableArray<PreviewData> markets,PortfolioRiskAxis axis,CurveShockSizing.ShockDefaultOffer shockDefault)=>new{
        axis.Id,axis.Label,coordinate=CurveRiskAxes.Coordinate(axis.Coordinate),kind=axis.Request.Target.Kind,
        unit=Unit(markets,axis.Unit),priceUnit=PriceUnitReference(axis.Unit),factor=axis.Request,shockDefault};
    // The exact price unit a size is saved against, in the shape a definition's sizes name it.
    private static object PriceUnitReference(PriceUnit unit)=>new{unit.Currency,unit.Quantity,multiplier=unit.Multiplier.ToString()};
    private static object Factor(ImmutableArray<PreviewData> markets,PortfolioRiskAxis axis)
    {
        var quote=axis.Quote;
        var contract=quote is null?null:markets.SelectMany(m=>m.Contracts).Single(c=>c.Key==quote.Contract);
        return new{axis.Id,axis.Label,coordinate=CurveRiskAxes.Coordinate(axis.Coordinate),kind=axis.Request.Target.Kind,
            factor=axis.Request,seriesId=quote?.Input.Series.Id,quote=quote?.Quote.Code,unit=Unit(markets,axis.Unit),
            priceUnit=PriceUnitReference(axis.Unit),curves=new[]{axis.Target.Curve.Code},
            contractId=contract?.Key.Id,deliveryFrom=contract?.DeliveryFrom.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),deliveryTo=contract?.DeliveryTo.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),
            value=quote?.BaseValue.ToString(),observation=quote?.Observation,source=quote?.Source,role=quote?.Role.ToString()};
    }
    private static object Scenario(Prepared prepared)
    {
        string Digest(object value)=>Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,RiskJobs.Json)));
        var id=Digest(new{version="portfolio_curve_scenario_v1",markets=prepared.Portfolio.Markets.OrderBy(m=>m.Data.DefinitionRevision.RevisionId)
            .Select(m=>new{m.Data.DefinitionRevision,Id=m.ScenarioId})});
        string? parent=null;
        foreach(var shift in prepared.Stress){parent=id;id=Digest(new{version="portfolio_curve_scenario_v1",parent,shift});}
        foreach(var shift in prepared.VolatilityStress){parent=id;id=Digest(new{version="portfolio_curve_scenario_v1",parent,volShift=shift});}
        var depth=prepared.Stress.Length+prepared.VolatilityStress.Length;
        var stress=prepared.Request.Stress.IsDefault?ImmutableArray<CurveShiftRequest>.Empty:prepared.Request.Stress;
        if(prepared.VolatilityStress.IsEmpty)
            return new{id,parentId=parent,depth,isBase=depth==0,convention=CurveShift.ParentAdditive,stress};
        return new{id,parentId=parent,depth,isBase=false,convention=CurveShift.ParentAdditive,stress,
            volatilityStress=prepared.Request.VolatilityStress!.Value};
    }
}
