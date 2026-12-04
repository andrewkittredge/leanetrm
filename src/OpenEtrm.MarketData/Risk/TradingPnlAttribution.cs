using System.Collections.Immutable;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Risk;

// A factor's exact price change between the closes. It has none when the closing endpoint has no exact price for it.
public sealed record PnlFactorMovement(string Axis,PriceUnit Unit,ExactDecimal? Change);
// An option series' exact annualized volatility movement between the closes under the selected volatility dynamics.
// Under sticky_strike_v1: EffectiveChange = sigma_close - sigma_open (fixed strike).
// Under sticky_moneyness_model_v1: EffectiveChange = sigma_close - (sigma_open + sigma_hat_open(k_close) - sigma_hat_open(k_open)) (fixed moneyness).
public sealed record PnlVolatilityMovement(string Axis,Guid VolatilityInputId,string Dynamics,string OpeningVolatility,
    string? ClosingVolatility,string? SmileSlide,string? EffectiveChange,string? UnavailableReason);
public sealed record PnlGreekRun
{
    public ResolvedCalculationContext Context{get;}
    public string GraphManifestId{get;}
    public ConnectedFiniteDifferenceRun Risk{get;}
    internal PreparedConnectedPortfolioRisk Prepared{get;}
    private PnlGreekRun(PreparedConnectedPortfolioRisk prepared,ConnectedFiniteDifferenceRun risk)
    {Prepared=prepared;Context=prepared.Scenario.Plan.Context;GraphManifestId=prepared.Scenario.Plan.ManifestId;Risk=risk;}
    public PnlAccountingPoint OpeningPoint(ImmutableArray<AccountingFlow> flows,PnlAccountingCoverage coverage)
    {
        RiskEngine.RequireActualAccounting(Prepared);
        if(Risk.Repricing.Groups.Any(g=>g.Measure!=ValuationMeasure.PresentValue))
            throw new MarketDataException("pnl_pv_basis","A remaining-value accounting point requires actual present value.");
        var bases=RiskEngine.AccountingValueBases(Prepared);
        return new(Context.ContextId,Risk.Repricing.SnapshotId,Context.ValuationAt,Context.KnownAt,
            [..Risk.Repricing.Groups.SelectMany(g=>g.Positions).Select(p=>
            {
                var key=new AccountingPositionKey(p.Owner,p.BindingId,p.BookId);
                if(!bases.TryGetValue(key,out var basis))
                    throw new MarketDataException("pnl_greek_context","Each repriced opening holding must match its exact prepared valuation source.");
                return new PnlPositionValue(key,p.Value){ValueBasis=basis,UnassessedDays=p.UnassessedDays,MissingAssessments=[..p.Entries.SelectMany(e=>e.MissingAssessments).Distinct()]};
            })],flows,coverage)
            {ValueSources=[Prepared]};
    }
    public static PnlGreekRun Capture(PreparedConnectedPortfolioRisk prepared,ConnectedFiniteDifferenceRun risk)
    {
        if(prepared is null||risk?.Repricing is not {} run||run.BaseScenario.Id!=prepared.Scenario.Id||
            run.BaseScenario.ManifestId!=prepared.Scenario.Plan.ManifestId||run.SnapshotId!=prepared.Market.Snapshot.Id)
            throw new MarketDataException("pnl_greek_context","Capture Greeks only from their exact prepared valuation scenario.");
        if(!risk.Derivatives.IsDefaultOrEmpty)RiskEngine.RequireStaticDerivatives(prepared.UnitContracts);
        return new(prepared,risk);
    }
}
public sealed record PnlGreekContribution(string Formula,ImmutableArray<string> Axes,ImmutableArray<PriceUnit> Units,
    ExactFiniteDifferenceEstimate Estimate,ExactMoney? Amount,string? UnavailableReason)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Measure{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<ScenarioFactorUnit>? FactorUnits{get;init;}
}
public sealed record PnlAttributionPosition(PnlAccountingPosition Accounting,ImmutableArray<PnlGreekContribution> Contributions,
    ExactMoney ExplainedValueMovement,ExactMoney ResidualValueMovement);
public sealed record PnlGreekEffect(ExactMoney? Amount,int Unavailable);
public sealed record PnlAttributionReport(PnlAccountingReport Accounting,string Policy,
    ImmutableArray<PnlAttributionPosition> Positions,ImmutableArray<PnlGreekRun> Evidence,ImmutableArray<PnlFactorMovement> Moves)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<PnlVolatilityMovement> VolatilityMoves{get;init;}=[];
}

public static class TradingPnlAttribution
{
    public const string OpeningGreeks="opening_central_greeks_value_movement_v1";
    public const string OpeningGreeksWithVolatility="opening_central_greeks_with_volatility_v1";
    public const string UnstableEstimate="finite_difference_unstable",ClosingPriceUnavailable="closing_exact_price_unavailable",
        ClosingVolatilityUnavailable="closing_volatility_unavailable";
    public static PnlAttributionReport Explain(PnlAccountingReport accounting,ImmutableArray<PnlGreekRun> evidence,
        ImmutableArray<PnlFactorMovement> moves,string policy)
        =>Explain(accounting,evidence,moves,[],policy);
    public static PnlAttributionReport Explain(PnlAccountingReport accounting,ImmutableArray<PnlGreekRun> evidence,
        ImmutableArray<PnlFactorMovement> moves,ImmutableArray<PnlVolatilityMovement> volatilityMoves,string policy)
    {
        var withVolatility=policy==OpeningGreeksWithVolatility;
        if(policy is not(OpeningGreeks or OpeningGreeksWithVolatility))
            throw Error("pnl_attribution_policy","Select an explicit supported opening-central-Greeks value-movement policy.");
        if(accounting is null||evidence.IsDefault||moves.IsDefault||volatilityMoves.IsDefault||
            moves.Any(m=>m is null||string.IsNullOrWhiteSpace(m.Axis)||m.Unit is null)||
            moves.Select(m=>m.Axis).Distinct(StringComparer.Ordinal).Count()!=moves.Length)
            throw Error("pnl_factor_movement","Supply distinct exact factor movements and their units.");
        if(!withVolatility&&!volatilityMoves.IsEmpty)
            throw Error("pnl_attribution_policy","Volatility attribution requires the opening_central_greeks_with_volatility_v1 policy.");
        if(volatilityMoves.Any(m=>m is null||string.IsNullOrWhiteSpace(m.Axis)||m.VolatilityInputId==Guid.Empty||
            m.Dynamics is not(VolSurfaceDynamics.StickyStrike or VolSurfaceDynamics.StickyMoneynessModel)||
            string.IsNullOrWhiteSpace(m.OpeningVolatility))||
            volatilityMoves.Select(m=>m.Axis).Distinct(StringComparer.Ordinal).Count()!=volatilityMoves.Length||
            volatilityMoves.Select(m=>m.VolatilityInputId).Distinct().Count()!=volatilityMoves.Length)
            throw Error("pnl_factor_movement","Supply distinct option volatility movements with explicit volatility dynamics.");
        var changes=moves.ToDictionary(m=>m.Axis,StringComparer.Ordinal);
        var volChanges=volatilityMoves.ToDictionary(m=>m.Axis,StringComparer.Ordinal);
        if(changes.Keys.Any(volChanges.ContainsKey))
            throw Error("pnl_factor_movement","Price and volatility sensitivity axes must be distinct.");
        var opening=accounting.Opening.Positions.ToDictionary(p=>p.Position);
        var actual=accounting.Positions.ToDictionary(p=>p.Position);
        var contributions=new Dictionary<AccountingPositionKey,List<PnlGreekContribution>>();
        var inputOwners=new Dictionary<InputKey,string>();var axisInputs=new Dictionary<string,InputKey>(StringComparer.Ordinal);
        var volInputOwners=new Dictionary<Guid,string>();var axisVolInputs=new Dictionary<string,Guid>(StringComparer.Ordinal);
        var used=new HashSet<string>(StringComparer.Ordinal);var usedVol=new HashSet<string>(StringComparer.Ordinal);
        var distinct=new HashSet<(AccountingPositionKey,string,string,string?)>();
        foreach(var source in evidence)
        {
            if(source?.Context is not {} context||source.Risk is not {} run||run.Repricing is not {} repricing||repricing.Detail!=RiskDetail.Holdings||
                context.ContextId!=accounting.Opening.ContextId||context.ValuationAt!=accounting.Opening.At||context.KnownAt!=accounting.Opening.KnownAt||
                repricing.SnapshotId!=accounting.Opening.SnapshotId||repricing.BaseScenario.ManifestId!=source.GraphManifestId||repricing.NumericalPolicy!=RiskEngine.ExactNumericalPolicy||
                run.Request.Convention!=ConnectedFiniteDifferenceRequest.HalfNominalDouble||!accounting.Opening.ValueSources.Any(p=>ReferenceEquals(p,source.Prepared)))
                throw Error("pnl_greek_context","Opening Greeks require the exact opening retained valuation context, manifest, snapshot and holding details.");
            if(run.Derivatives.IsDefault||run.Derivatives.Length!=2*run.Request.Axes.Length+run.Request.Mixed.Length)
                throw Error("pnl_greek_coverage","Every selected axis and mixed pair requires its complete derivative result.");
            foreach(var group in repricing.Groups)
            {
                if(group.Measure!=ValuationMeasure.PresentValue)throw Error("pnl_pv_basis","Attribution requires remaining present value, not an execution-P&L substitute.");
                foreach(var position in group.Positions)
                {
                    var key=new AccountingPositionKey(position.Owner,position.BindingId,position.BookId);
                    if(!opening.TryGetValue(key,out var value)||value.RemainingValue!=position.Value)
                        throw Error("pnl_greek_context","Each repriced opening holding must match its exact owned accounting value.");
                }
            }
            var runDynamics=source.Prepared.Scenario.VolatilityDynamics;
            var runInputs=new Dictionary<string,InputKey>(StringComparer.Ordinal);
            var runVolInputs=new Dictionary<string,Guid>(StringComparer.Ordinal);
            var declaredVolById=source.Prepared.UnitContracts.SelectMany(c=>c.Volatility).DistinctBy(v=>v.Id).ToDictionary(v=>v.Id);
            foreach(var axis in run.Request.Axes)
            {
                if(axis.Bump is PriceSensitivityInput)
                {
                    if(!changes.TryGetValue(axis.Id,out var movement)||axis.Bump.Unit.Price!=movement.Unit)
                        throw Error("pnl_factor_unit","Each opening sensitivity axis requires an explicit closing movement in the exact same unit.");
                    var input=PrimitiveInput(repricing,axis);
                    if(inputOwners.TryGetValue(input,out var priorAxis)&&priorAxis!=axis.Id||axisInputs.TryGetValue(axis.Id,out var priorInput)&&priorInput!=input)
                        throw Error("pnl_factor_overlap","Attribution requires one canonical axis per primitive live quote, across every market partition.");
                    inputOwners[input]=axis.Id;axisInputs[axis.Id]=input;runInputs[axis.Id]=input;
                    used.Add(axis.Id);
                }
                else if(withVolatility&&SingleVolatilityTarget(axis.Bump) is {} volId)
                {
                    if(!volChanges.TryGetValue(axis.Id,out var volMove)||volMove.VolatilityInputId!=volId)
                        throw Error("pnl_factor_movement","Each opening volatility sensitivity axis requires a matching volatility movement.");
                    var expectedDynamics=runDynamics??VolSurfaceDynamics.StickyStrike;
                    if(volMove.Dynamics!=expectedDynamics)
                        throw Error("pnl_greek_context","Each option volatility movement must match the opening scenario's volatility dynamics.");
                    if(!declaredVolById.TryGetValue(volId,out var declaredInput)||declaredInput.Value!=volMove.OpeningVolatility)
                        throw Error("pnl_greek_context","Each option volatility movement must retain the exact declared opening volatility.");
                    if(volInputOwners.TryGetValue(volId,out var priorAxis)&&priorAxis!=axis.Id||axisVolInputs.TryGetValue(axis.Id,out var priorId)&&priorId!=volId)
                        throw Error("pnl_factor_overlap","Attribution requires one canonical axis per declared option volatility input.");
                    volInputOwners[volId]=axis.Id;axisVolInputs[axis.Id]=volId;runVolInputs[axis.Id]=volId;
                    usedVol.Add(axis.Id);
                }
                else throw Error("pnl_factor_basis","This policy explains primitive live market quotes and declared single-series option volatilities only.");
            }
            var declared=source.Prepared.DeclaredPriceInputs;
            var declaredVol=source.Prepared.DeclaredVolatilityInputs;
            foreach(var derivative in run.Derivatives)
            {
                FiniteDifferenceTolerance tolerance;
                var diagonal=derivative.Formula is RiskEngine.CentralDelta or RiskEngine.CentralGamma;
                var isVolAxis=diagonal&&runVolInputs.ContainsKey(derivative.Id);
                if(isVolAxis)
                {
                    var axis=run.Request.Axes.SingleOrDefault(a=>a.Id==derivative.Id);
                    if(axis is null||!derivative.Axes.SequenceEqual(new[]{axis.Id}))throw Error("pnl_greek_context","A derivative must retain its selected axis.");
                    // Second-order volatility curvature (vomma) remains in the explicit residual; only vega is attributed.
                    if(derivative.Formula==RiskEngine.CentralGamma)continue;
                    tolerance=axis.DeltaTolerance;
                    if(derivative.FactorUnits.Length!=1||derivative.FactorUnits[0]!=axis.Bump.Unit)
                        throw Error("pnl_factor_unit","Volatility derivative movements require their exact retained factor unit.");
                    ValidateGroups(derivative,repricing);
                    var volId=runVolInputs[axis.Id];
                    var volMove=volChanges[axis.Id];
                    var openInput=declaredVolById[volId];
                    SignedRatio? deltaSigma=null;
                    if(volMove.EffectiveChange is {} changeText)
                    {
                        if(!SignedRatio.TryParse(changeText,out var parsed))
                            throw Error("pnl_factor_movement","Supply exact decimal volatility changes for option volatility attribution.");
                        deltaSigma=parsed;
                    }
                    foreach(var group in derivative.Groups)foreach(var position in group.Positions)
                    {
                        var key=new AccountingPositionKey(position.Owner,position.BindingId,position.BookId);
                        if(!actual.TryGetValue(key,out var row)||!row.HeldAtOpening||!distinct.Add((key,RiskEngine.CentralVega,axis.Id,null)))
                            throw Error("pnl_greek_context","A Greek must address one distinct opening holding, formula and axis tuple.");
                        var estimate=position.Estimate;
                        if(new[]{estimate.Half,estimate.Nominal,estimate.Double}.Any(v=>v.Currency!=row.Currency)||
                            RiskEngine.AssessFiniteDifference(estimate.Half,estimate.Nominal,estimate.Double,tolerance).Stable!=estimate.Stable)
                            throw Error("pnl_greek_context","Derivative currencies and convergence must match their retained numerical contract.");
                        if(!declaredVol.TryGetValue((position.Owner,position.BindingId),out var pricedVol))
                            throw Error("pnl_greek_context","A repriced holding must belong to its captured valuation source.");
                        if(!pricedVol.Contains(volId))
                        {
                            if(new[]{estimate.Half,estimate.Nominal,estimate.Double}.Any(v=>v.Numerator!="0"))
                                throw Error("pnl_greek_context","A holding's value moved with a volatility input outside its declared dependencies.");
                            continue;
                        }
                        ExactMoney? amount=null;
                        if(estimate.Stable&&deltaSigma is {} ds)
                        {
                            if(axis.Bump.Unit==ScenarioFactorUnit.AnnualizedVolatility)
                                amount=estimate.Nominal.Scale(ds);
                            else if(axis.Bump.Unit==ScenarioFactorUnit.RelativeVolatility)
                                amount=estimate.Nominal.DivideBy(openInput.Ratio).Scale(ds);
                            else throw Error("pnl_factor_unit","Unsupported volatility sensitivity factor unit.");
                        }
                        if(!contributions.TryGetValue(key,out var values))contributions.Add(key,values=[]);
                        values.Add(new(RiskEngine.CentralVega,derivative.Axes,[],estimate,amount,
                            amount is not null?null:deltaSigma is null?(volMove.UnavailableReason??ClosingVolatilityUnavailable):UnstableEstimate)
                            {Measure=VolSurfaceDynamics.VegaMeasure(volMove.Dynamics),FactorUnits=derivative.FactorUnits});
                    }
                    continue;
                }
                if(diagonal)
                {
                    var axis=run.Request.Axes.SingleOrDefault(a=>a.Id==derivative.Id);
                    if(axis is null||!derivative.Axes.SequenceEqual(new[]{axis.Id}))throw Error("pnl_greek_context","A derivative must retain its selected axis.");
                    tolerance=derivative.Formula==RiskEngine.CentralDelta?axis.DeltaTolerance:axis.GammaTolerance;
                }
                else if(derivative.Formula==RiskEngine.CentralMixedGamma)
                {
                    var pair=run.Request.Mixed.SingleOrDefault(p=>p.Id==derivative.Id);
                    if(pair is null||!derivative.Axes.SequenceEqual(new[]{pair.FirstAxis,pair.SecondAxis}))throw Error("pnl_greek_context","A mixed derivative must retain its selected ordered axes.");
                    tolerance=pair.Tolerance;
                }
                else throw UnsupportedFormula();
                var denominators=derivative.Formula==RiskEngine.CentralGamma?ImmutableArray.Create(derivative.Axes[0],derivative.Axes[0]):derivative.Axes;
                if(derivative.FactorUnits.Length!=denominators.Length||denominators.Where((a,n)=>!changes.TryGetValue(a,out var m)||m.Unit!=derivative.FactorUnits[n].Price).Any())
                    throw Error("pnl_factor_unit","Derivative movements require their exact retained factor units.");
                ValidateGroups(derivative,repricing);
                // The inputs this derivative moves, and each factor's closing movement: none without an exact closing price.
                var inputs=derivative.Axes.Select(a=>runInputs.TryGetValue(a,out var input)?input:
                    throw Error("pnl_greek_context","A derivative must address the axes its own run selected.")).ToArray();
                var moved=derivative.Axes.Select(a=>changes[a].Change).ToArray();
                string? measure=withVolatility||runDynamics is not null?derivative.Formula switch
                {
                    RiskEngine.CentralDelta=>VolSurfaceDynamics.DeltaMeasure(runDynamics),
                    RiskEngine.CentralGamma=>VolSurfaceDynamics.GammaMeasure(runDynamics),
                    RiskEngine.CentralMixedGamma=>VolSurfaceDynamics.MixedGammaMeasure(runDynamics),
                    _=>null
                }:null;
                foreach(var group in derivative.Groups)foreach(var position in group.Positions)
                {
                    var key=new AccountingPositionKey(position.Owner,position.BindingId,position.BookId);
                    var first=derivative.Axes[0];string? second=derivative.Axes.Length==2?derivative.Axes[1]:null;
                    if(second is not null&&StringComparer.Ordinal.Compare(first,second)>0)(first,second)=(second,first);
                    if(!actual.TryGetValue(key,out var row)||!row.HeldAtOpening||!distinct.Add((key,derivative.Formula,first,second)))
                        throw Error("pnl_greek_context","A Greek must address one distinct opening holding, formula and axis tuple.");
                    var estimate=position.Estimate;
                    if(new[]{estimate.Half,estimate.Nominal,estimate.Double}.Any(v=>v.Currency!=row.Currency)||
                        RiskEngine.AssessFiniteDifference(estimate.Half,estimate.Nominal,estimate.Double,tolerance).Stable!=estimate.Stable)
                        throw Error("pnl_greek_context","Derivative currencies and convergence must match their retained numerical contract.");
                    // A holding is explained by the price inputs its valuation declares; no other input can move its value.
                    if(!declared.TryGetValue((position.Owner,position.BindingId),out var priced))
                        throw Error("pnl_greek_context","A repriced holding must belong to its captured valuation source.");
                    if(!inputs.All(priced.Contains))
                    {
                        if(new[]{estimate.Half,estimate.Nominal,estimate.Double}.Any(v=>v.Numerator!="0"))
                            throw Error("pnl_greek_context","A holding's value moved with a price input outside its declared dependencies.");
                        continue;
                    }
                    // An estimate explains an amount only when it converged and every factor it uses has a closing movement.
                    ExactMoney? amount=null;
                    if(estimate.Stable&&moved.All(m=>m is not null))
                    {
                        amount=estimate.Nominal.Scale(moved[0]!.Value);
                        if(derivative.Formula==RiskEngine.CentralGamma)amount=amount.Scale(moved[0]!.Value).DivideBy(ExactDecimal.Parse("2"));
                        if(derivative.Formula==RiskEngine.CentralMixedGamma)amount=amount.Scale(moved[1]!.Value);
                    }
                    if(!contributions.TryGetValue(key,out var values))contributions.Add(key,values=[]);
                    values.Add(new(derivative.Formula,derivative.Axes,[..derivative.FactorUnits.Select(u=>u.Price??throw Error("pnl_factor_unit","This attribution policy requires price-coordinate units."))],estimate,amount,amount is not null?null:moved.Any(m=>m is null)?ClosingPriceUnavailable:UnstableEstimate){Measure=measure});
                }
            }
        }
        if(changes.Keys.Any(k=>!used.Contains(k))||volChanges.Keys.Any(k=>!usedVol.Contains(k)))
            throw Error("pnl_factor_movement","A movement must belong to a selected sensitivity axis.");
        var rows=accounting.Positions.Select(row=>
        {
            var terms=contributions.TryGetValue(row.Position,out var found)?found.ToImmutableArray():ImmutableArray<PnlGreekContribution>.Empty;
            var explained=terms.Where(t=>t.Amount is not null).Select(t=>t.Amount!).Aggregate(ExactMoney.Parse("0",row.Currency),(a,b)=>a.Add(b));
            return new PnlAttributionPosition(row,terms,explained,row.ValueMovement.Subtract(explained));
        }).ToImmutableArray();
        return new(accounting,policy,rows,evidence,moves){VolatilityMoves=volatilityMoves};
    }
    private static void ValidateGroups(ConnectedDerivativeResult derivative,ConnectedScenarioRiskRun repricing)
    {
        if(derivative.Groups.IsDefault||derivative.Groups.Length!=repricing.Groups.Length||derivative.Groups.Select(g=>g.Group).Distinct().Count()!=derivative.Groups.Length)
            throw Error("pnl_greek_coverage","Every derivative requires the complete selected holding groups.");
        foreach(var group in derivative.Groups)
        {
            if(group.Group<0||group.Group>=repricing.Groups.Length||group.Positions.IsDefault)throw Error("pnl_greek_coverage","A derivative group must belong to its captured base.");
            var basis=repricing.Groups[group.Group].Positions;
            if(group.Positions.Length!=basis.Length||!group.Positions.Select(p=>(p.Owner,p.BindingId,p.BookId,p.ValuationId)).ToHashSet().SetEquals(basis.Select(p=>(p.Owner,p.BindingId,p.BookId,p.ValuationId))))
                throw Error("pnl_greek_coverage","Every derivative must retain the exact base trade, binding, book and valuation identities.");
        }
    }
    private static Guid? SingleVolatilityTarget(SensitivityInput bump)=>bump switch
    {
        VolatilitySensitivityInput v when v.Targets.Length==1&&v.Targets[0].Weight==ExactDecimal.Parse("1")=>v.Targets[0].InputId,
        RelativeVolatilitySensitivityInput r=>r.InputId,
        _=>null
    };
    // The mixed second differences an attribution needs: one for each pair of axes whose price inputs a single
    // holding's valuation declares together. Dependencies identify this work; every other pair's mixed difference
    // is exactly zero.
    public static ImmutableArray<ConnectedMixedSensitivity> JointPairs(PreparedConnectedPortfolioRisk prepared,
        ImmutableArray<(string Axis,InputKey Input)> axes,FiniteDifferenceTolerance tolerance)
    {
        if(prepared is null||axes.IsDefault)throw Error("pnl_greek_context","Supply the prepared opening valuation and its selected price axes.");
        var priced=prepared.DeclaredPriceInputs.Values.Distinct().ToArray();
        return [..axes.SelectMany((a,n)=>axes.Skip(n+1).Where(b=>priced.Any(inputs=>inputs.Contains(a.Input)&&inputs.Contains(b.Input)))
            .Select(b=>new ConnectedMixedSensitivity(a.Axis+"_"+b.Axis,a.Axis,b.Axis,tolerance)))];
    }
    // One formula's opening-Greek amounts over holdings of one currency, for every factor or for one axis.
    public static PnlGreekEffect Effect(IEnumerable<PnlAttributionPosition> positions,string formula,string? axis=null)=>
        formula is RiskEngine.CentralDelta or RiskEngine.CentralGamma or RiskEngine.CentralMixedGamma or RiskEngine.CentralVega
            ?Summarize(positions,c=>c.Formula==formula&&(axis is null||c.Axes.Contains(axis))):throw UnsupportedFormula();
    // What every opening Greek explains together, over holdings of one currency.
    public static PnlGreekEffect Explained(IEnumerable<PnlAttributionPosition> positions)=>Summarize(positions,_=>true);
    // Unavailable estimates are counted, never read as zero: an effect none of whose estimates is available has no amount.
    private static PnlGreekEffect Summarize(IEnumerable<PnlAttributionPosition> positions,Func<PnlGreekContribution,bool> selected)
    {
        var rows=positions?.ToArray()??[];
        if(rows.Length==0||rows.Any(r=>r is null||r.Accounting.Currency!=rows[0].Accounting.Currency))
            throw Error("pnl_position","Summarize the holdings of one currency.");
        var terms=rows.SelectMany(r=>r.Contributions).Where(selected).ToArray();
        var unavailable=terms.Count(c=>c.Amount is null);
        var amount=unavailable>0&&unavailable==terms.Length?null:
            terms.Where(c=>c.Amount is not null).Select(c=>c.Amount!).Aggregate(ExactMoney.Parse("0",rows[0].Accounting.Currency),(a,b)=>a.Add(b));
        return new(amount,unavailable);
    }
    private static InputKey PrimitiveInput(ConnectedScenarioRiskRun run,ConnectedSensitivityAxis axis)
    {
        if(axis.Bump is not PriceSensitivityInput {Bump:{} bump}||bump.Coordinate!=CurveShockCoordinate.MarketQuote)throw Error("pnl_factor_basis","This policy explains primitive live market quotes only.");
        var indices=run.Set.Scenarios.Select((s,n)=>(Sample:s,Index:n)).Where(s=>s.Sample.Shifts.Length==1&&s.Sample.Shifts[0].Coordinate==bump.Coordinate&&s.Sample.Shifts[0].Target==bump.Target).Select(s=>s.Index).ToArray();
        if(indices.Length==0||indices.Any(i=>i>=run.Scenarios.Length))throw Error("pnl_factor_basis","A selected axis needs its actual retained repricing shifts.");
        var shifts=indices.SelectMany(i=>run.Scenarios[i].Scenario.Shifts).ToArray();
        var inputs=shifts.Where(s=>s.Input is not null).Select(s=>s.Input!.Value).Distinct().ToArray();
        if(inputs.Length!=1||inputs[0].Use!=InputUse.Variable||shifts.Any(s=>s.Input is null||s.Unit!=bump.Unit))
            throw Error("pnl_factor_basis","One explicit scalar movement must resolve to one primitive live input in the exact unit; baskets and output overlays require a different policy.");
        return inputs[0];
    }
    private static MarketDataException UnsupportedFormula()=>
        Error("pnl_attribution_policy","Only the declared central first, diagonal second, mixed second and option volatility derivatives are supported.");
    private static MarketDataException Error(string code,string message)=>new(code,message);
}
