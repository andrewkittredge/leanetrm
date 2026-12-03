using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

// The model a calculation selects for European series: the formula's numerical policy, and whether the fallback at
// discounted intrinsic is declared ("none" makes those series structured errors).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesOptionEuropeanPolicy([property:JsonRequired]string NumericalPolicy,[property:JsonRequired]string CalibrationFallback);

// The futures-option valuation a calculation selects: the observation role options are calibrated and valued at, the
// tree and solver's numerical policy, the scenario policy that holds each series' calibration under futures shocks, and
// whether the intrinsic fallback is declared ("none" makes those series structured errors). The numerical policy and
// the fallback govern American series; a European series is valued under the European member, and refused without it.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record FuturesOptionValuationPolicy(string ObservationRole,string NumericalPolicy,string ScenarioPolicy,string CalibrationFallback)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FuturesOptionPhysicalValuationPolicy? Physical{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FuturesOptionCashValuationPolicy? CashFunding{get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public FuturesOptionEuropeanPolicy? European{get;init;}
    public const string NoFallback="none";
    // The policy stated before European series were admitted (D449). Retained runs and the checks pinned to it keep its bytes.
    public static FuturesOptionValuationPolicy Release1=>new(FuturesOptionPricing.DailySettlement,OptionNumericalPolicies.CoxRossRubinstein,
        FuturesOptionPricing.ScenarioPolicy,ImpliedVolatility.FallbackMode);
    // The policy the Blotter's trading_workspace_v1 convention, the portfolio risk catalog and the trading P&L state.
    public static FuturesOptionValuationPolicy Release2=>Release1 with{European=new(OptionNumericalPolicies.Black76,ImpliedVolatility.DiscountedFallbackMode)};
    // Explicit opt-in surface-backed option valuation (D512 Increment 2 / D514). Never selected automatically.
    public static FuturesOptionValuationPolicy SurfaceBound=>Release2 with{ScenarioPolicy=FuturesOptionPricing.SurfaceBoundScenarioPolicy};
    // The American members' numerical policy.
    internal OptionNumericalPolicy Validate()
    {
        Physical?.Validate();
        CashFunding?.Validate();
        if(ObservationRole!=FuturesOptionPricing.DailySettlement
            ||ScenarioPolicy is not(FuturesOptionPricing.ScenarioPolicy or FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            ||CalibrationFallback is not(ImpliedVolatility.FallbackMode or NoFallback))
            throw new MarketDataException("option_policy",$"Select the {FuturesOptionPricing.DailySettlement} role, the {FuturesOptionPricing.ScenarioPolicy} or "+
                $"{FuturesOptionPricing.SurfaceBoundScenarioPolicy} scenario policy and an explicit calibration fallback ({ImpliedVolatility.FallbackMode} or {NoFallback}).");
        if(ScenarioPolicy==FuturesOptionPricing.SurfaceBoundScenarioPolicy&&(Physical is not null||CashFunding is not null))
            throw new MarketDataException("option_policy","Physical and cash-funding option projections require option_implied_volatility_held_v1; vol_surface_bound_v1 is not supported for lifecycle projections.");
        if(European is {} european&&(european.NumericalPolicy!=OptionNumericalPolicies.Black76||
            european.CalibrationFallback is not(ImpliedVolatility.DiscountedFallbackMode or NoFallback)))
            throw new MarketDataException("option_policy",$"For European series select the {OptionNumericalPolicies.Black76} numerical policy and an explicit "+
                $"calibration fallback ({ImpliedVolatility.DiscountedFallbackMode} or {NoFallback}).");
        var american=OptionNumericalPolicies.Require(NumericalPolicy);
        if(american.Lattice==OptionLattice.ClosedForm)
            throw new MarketDataException("option_policy",$"The numerical policy '{NumericalPolicy}' prices European series: select it in the European member, and a tree for American series.");
        return american;
    }
    // The numerical policy of the model that prices a series' stated exercise style, and whether that model's fallback is declared.
    internal OptionNumericalPolicy NumericalFor(FuturesOptionSeriesSpecification series)=>
        OptionNumericalPolicies.Require(IsEuropean(series)?EuropeanFor(series).NumericalPolicy:NumericalPolicy);
    internal bool FallbackDeclaredFor(FuturesOptionSeriesSpecification series)=>IsEuropean(series)?
        EuropeanFor(series).CalibrationFallback==ImpliedVolatility.DiscountedFallbackMode:CalibrationFallback==ImpliedVolatility.FallbackMode;
    private static bool IsEuropean(FuturesOptionSeriesSpecification series)=>series.Terms.ExerciseStyle==FuturesOptionTerms.European;
    private FuturesOptionEuropeanPolicy EuropeanFor(FuturesOptionSeriesSpecification series)=>European??throw new MarketDataException("option_policy",
        $"Option series {series.Key.Code} states European exercise and the option valuation policy names no European model.");
}

// The option work of one valuation: held option positions, distinct series, the tree prices their calibration evaluated and
// the tree prices the scenario valuations evaluated at the held calibrations. A series valued by the formula has no tree.
public sealed record FuturesOptionWork(int Positions,int UniqueSeries,int SolvedSeries,int FallbackSeries,int CalibrationTreePrices)
{
    public int ScenarioTreePrices{get;init;}
}

// Aggregate diagnostics retain each independent calibrated market; they do not
// merge discount contexts or pricing inputs across native versions.
internal sealed class FuturesOptionMarkets
{
    internal FuturesOptionMarkets(ImmutableArray<FuturesOptionMarket> sources)
    {
        var bindings=ImmutableDictionary.CreateBuilder<Guid,FuturesOptionMarketBinding>();
        foreach(var binding in sources.SelectMany(s=>s.Bindings))
            if(!bindings.TryAdd(binding.Key,binding.Value))
                throw new MarketDataException("option_market_context","One option instrument cannot select conflicting market inputs in a calculation.");
        Bindings=bindings.ToImmutable();
        VolSurfaceBindings=[..sources.SelectMany(s=>s.VolSurfaceBindings)
            .OrderBy(b=>b.DefinitionRevisionId).ThenBy(b=>b.Product.ReferenceCatalogId).ThenBy(b=>b.Product.ReferenceRevisionId).ThenBy(b=>b.Product.Code,StringComparer.Ordinal)];
    }
    internal ImmutableDictionary<Guid,FuturesOptionMarketBinding> Bindings{get;}
    internal ImmutableArray<RetainedVolSurfaceBinding> VolSurfaceBindings{get;}
    internal int TreePrices=>Bindings.Values.Sum(b=>b.TreePrices);
    internal ImmutableArray<FuturesOptionCalibrationReceipt> Receipts=>[..Bindings.Values.Select(b=>b.Receipt).OrderBy(r=>r.InstrumentId)];
}

// One market's option and premium valuation inputs for a set of held positions: each distinct series calibrated once from
// the unshocked base, and the context's payment-discount selection for each currency. A position-specific failure is kept
// against its binding with its structured code; any other failure fails the preparation.
internal sealed class FuturesOptionMarket
{
    // The codes that concern one option series or one premium; a read lists the position and values the rest.
    internal static bool Excludable(string? code)=>ValuationStatus.PositionSpecific(code)||code is "option_settlement_missing" or "option_underlying_missing" or
        "option_settlement_below_intrinsic" or "option_settlement_above_bound" or "option_calibration_nonconvergent" or
        "option_calibration_fallback_undeclared" or "option_input" or "option_expired" or "discount_coverage";

    internal required ImmutableDictionary<Guid,FuturesOptionMarketBinding> Bindings{get;init;}
    internal required ImmutableDictionary<Guid,ExactDecimal> Settlements{get;init;}
    internal required ImmutableDictionary<Guid,string> OptionFailures{get;init;}
    internal required ImmutableDictionary<Guid,CashPayment> Premiums{get;init;}
    internal required ImmutableDictionary<Guid,string> PremiumFailures{get;init;}
    internal required ImmutableDictionary<ReferenceKey,CurrencyDefaultDiscounting> Discounting{get;init;}
    // The snapshot's valuation instant, at which premium cash is pending or settled for both its value and its state.
    internal required MarketSnapshot Snapshot{get;init;}
    internal required ImmutableDictionary<MeasureBinding,RecordedCashValuation> CashStates{get;init;}
    internal ImmutableArray<RetainedVolSurfaceBinding> VolSurfaceBindings{get;init;}=[];

    private RecordedCashValuation Cash(FuturesOptionPosition position)=>CashStates[new(position.Trade,position.PremiumBinding)];
    internal string PremiumState(FuturesOptionPosition position)
    {
        var state=Cash(position);var remaining=state.Outstanding(Snapshot);
        if(remaining.Numerator=="0")return state.Quantity.Amount==default?"no_amount_due":"paid";
        if(state.Paid(Snapshot).Numerator!="0")return "part_paid";
        return Premiums[position.PremiumBinding].Due(Snapshot.ValuationAt)?"due_unpaid":"pending";
    }

    internal ImmutableArray<FuturesOptionCalibrationReceipt> Receipts=>[..Bindings.Values.OrderBy(b=>b.Instrument.Id).Select(b=>b.Receipt)];
    internal ImmutableArray<PortfolioDiscountEvidence> DiscountInputs=>[..Discounting.Values.SelectMany(d=>d.Inputs)
        .OrderBy(p=>p.Key.SideId).Select(p=>new PortfolioDiscountEvidence(p.Key.SideId,p.Key,p.Value))];
    internal string? Mode(Guid option)=>Bindings.TryGetValue(option,out var binding)?binding.Receipt.Mode:null;

    // The tree prices every binding's valuations have evaluated so far.
    internal int TreePrices=>Bindings.Values.Sum(b=>b.TreePrices);

    // The structured reason an option binding has no value, or null when it is valued. A closed option binding has no value
    // to give.
    internal string? Reason(FuturesOptionPosition position)=>position.OpenLots==default?null:OptionFailures.GetValueOrDefault(position.OptionBinding);
    // Premium cash is valued unless its pending payment date lies outside the selected curve (discount_coverage).
    internal string? PremiumReason(FuturesOptionPosition position)=>Cash(position).Outstanding(Snapshot).Numerator=="0"||Premiums[position.PremiumBinding].Due(Snapshot.ValuationAt)?null:PremiumFailures.GetValueOrDefault(position.PremiumBinding);

    internal ImmutableArray<ExcludedPosition> Unvalued(ImmutableArray<FuturesOptionPosition> positions)=>[..positions.SelectMany(p=>
        new[]{(Binding:p.OptionBinding,Reason:Reason(p)),(Binding:p.PremiumBinding,Reason:PremiumReason(p))}.Where(b=>b.Reason is not null)
            .Select(b=>new ExcludedPosition(p.Trade,b.Binding,p.Book.Id("id"),TradingReference.Trade(p.Head),FuturesOptionPositions.Type,b.Reason!)))];

    // The valued bindings: each option for its open lots and each trade's premium cash.
    internal ValuationPortfolio? Portfolio(ImmutableArray<FuturesOptionPosition> positions,ImmutableHashSet<Guid>? accountedFutures=null)
    {
        if(accountedFutures is not null&&positions.Any(p=>p.LinkedFutures.Any(f=>!accountedFutures.Contains(f))))
            throw new MarketDataException("pnl_option_successor_scope","Include every exercised or assigned option's native futures successor and its accepted margin/cash state in the P&L scope.");
        var trades=Trades(positions);
        if(trades.IsEmpty)return null;
        var instruments=trades.SelectMany(t=>t.Instruments).Select(i=>i.Instrument).DistinctBy(i=>i.Id).ToArray();
        return ValuationPortfolio.FromTrades(trades,new(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,null)
        {
            BindingStates=trades.SelectMany(t=>t.Instruments.Where(i=>CashStates.ContainsKey(new(t.Id,i.Id))).Select(i=>(Key:new MeasureBinding(t.Id,i.Id),State:(IBindingValuationState)CashStates[new(t.Id,i.Id)]))).ToImmutableDictionary(p=>p.Key,p=>p.State),
            // Once the operation has admitted every native successor, the old option/premium and the futures
            // retain independent ownership. The whole-scope value bridge captures the physical handoff once.
            AccountingFacts=trades.Where(t=>accountedFutures is not null||positions.Single(p=>p.Trade==t.Id).LinkedFutures.IsEmpty).SelectMany(t=>t.Instruments.Select(i=>(Key:new MeasureBinding(t.Id,i.Id),Facts:new BindingAccountingFacts(new(t.Id,i.Id,t.BookId),
                Snapshot.Knowledge!.ContextId,Snapshot.Knowledge.KnownAt,CashStates.TryGetValue(new(t.Id,i.Id),out var cash)?cash.KnownFlows(Snapshot):[]))))
                .ToImmutableDictionary(p=>p.Key,p=>p.Facts),
            OptionBindings=instruments.OfType<FuturesOptionInstrument>().ToImmutableDictionary(i=>i.Id,i=>Bindings[i.Id]),
            // Settled cash is worth nothing further and selects no discounting.
            InstrumentDiscounting=instruments.OfType<CashPayment>().Where(i=>Discounting.TryGetValue(i.Currency,out var d)&&d.Inputs.ContainsKey(i.Payment))
                .ToImmutableDictionary(i=>i.Id,i=>(ISideDiscounting)Discounting[i.Currency])
        });
    }
    internal ImmutableArray<Trade> Trades(ImmutableArray<FuturesOptionPosition> positions)=>[..positions.Select(p=>
        {
            var held=ImmutableArray.CreateBuilder<TradeInstrument>();
            if(p.OpenLots!=default&&Reason(p) is null)held.Add(new(p.OptionBinding,Bindings[p.OptionBinding].Instrument,new(p.OpenLots,p.LotQuantity)));
            var premium=Premiums[p.PremiumBinding];
            if(PremiumReason(p) is null)held.Add(new(p.PremiumBinding,premium,new(p.PremiumQuantity,premium.Currency)));
            return new Trade(p.Trade,p.Book.Id("id"),held.ToImmutable());
        }).Where(t=>!t.Instruments.IsEmpty)];

    internal FuturesOptionWork Work(ImmutableArray<FuturesOptionPosition> positions)
    {
        var receipts=Receipts;
        return new(positions.Count(p=>p.OpenLots!=default&&Reason(p) is null),receipts.Length+OptionFailures.Count,
            receipts.Count(r=>r.Mode==FuturesOptionPricing.SolvedMode),receipts.Count(r=>ImpliedVolatility.IsFallback(r.Mode)),CalibrationTreePrices(receipts));
    }
    // A solved series prices the tree at both bracket ends and once per halving; the fallback once at the bracket's foot.
    // A series calibrated by the formula or read from a bound volatility surface prices no tree.
    internal static int CalibrationTreePrices(IEnumerable<FuturesOptionCalibrationReceipt> receipts)=>receipts.Sum(r=>
        r.ScenarioPolicy==FuturesOptionPricing.SurfaceBoundScenarioPolicy||OptionNumericalPolicies.Require(r.NumericalPolicy).Lattice==OptionLattice.ClosedForm
            ?0:r.Mode==FuturesOptionPricing.SolvedMode?r.Iterations!.Value+2:1);
}

// The calibration of a set of option series from one snapshot's unshocked base: the bindings of the series that
// calibrated, with their settlements; each other series' structured failure; the payments other than the series' expiries
// that the discount curve does not cover; each currency's discounting; and the base build with each series' two requests.
internal sealed record FuturesOptionCalibrations(ImmutableDictionary<Guid,FuturesOptionMarketBinding> Bindings,ImmutableDictionary<Guid,ExactDecimal> Settlements,
    ImmutableDictionary<Guid,string> Failures,ImmutableArray<Guid> UncoveredPayments,ImmutableDictionary<ReferenceKey,CurrencyDefaultDiscounting> Discounting,
    CurveBuild? Basis,ImmutableDictionary<Guid,(CurveRequest Underlying,CurveRequest Settlement)> Requests)
{
    internal ImmutableArray<RetainedVolSurfaceBinding> VolSurfaceBindings{get;init;}=[];
}

internal static class FuturesOptionPortfolio
{
    internal sealed record Input(PreviewData Data,InputFrame Frame,ImmutableArray<FuturesOptionPosition> Positions);
    internal static async Task<ImmutableArray<Input>> Inputs(NpgsqlConnection connection,PreviewDatabase database,InputFrame frame,
        ImmutableArray<FuturesOptionPosition> positions,ImmutableArray<(PreviewData Data,InputFrame Frame)> supplied,bool requirePinned,CancellationToken ct)
    {
        var inputs=ImmutableArray.CreateBuilder<Input>();
        foreach(var group in positions.GroupBy(p=>new CatalogueSource(p.Definition,p.Reference.CatalogId,p.Reference.RevisionId))
            .OrderBy(g=>g.Key.DefinitionRevisionId))
        {
            var source=await MarketInputSelection.Resolve(database,connection,frame,group.Key,supplied,requirePinned,ct);
            inputs.Add(new(source.Data,source.Frame,[..group]));
        }
        return inputs.ToImmutable();
    }

    internal static async Task<FuturesOptionMarket> Prepare(NpgsqlConnection connection,Guid catalog,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        ImmutableArray<FuturesOptionPosition> positions,FuturesOptionValuationPolicy policy,CancellationToken ct,
        DateOnly? businessDate=null,ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerSurfaces=null,
        string? volatilityDynamics=null)
        =>(await PrepareCalculation(connection,catalog,data,frame,snapshot,positions,policy,ct,businessDate:businessDate,workerSurfaces:workerSurfaces,volatilityDynamics:volatilityDynamics))(ct);

    // All authorized reads finish here, on the caller. The returned calculation
    // owns these inputs and performs only calibration; it never uses connection.
    private static async Task<Func<CancellationToken,FuturesOptionMarket>> PrepareCalculation(NpgsqlConnection connection,Guid catalog,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        ImmutableArray<FuturesOptionPosition> positions,FuturesOptionValuationPolicy policy,CancellationToken ct,BlotterPricing.CalibrationWorkers? workers=null,
        DateOnly? businessDate=null,ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerSurfaces=null,
        string? volatilityDynamics=null)
    {
        ct.ThrowIfCancellationRequested();
        policy.Validate();
        if(positions.IsDefault||positions.Any(p=>p.Definition!=data.DefinitionRevision.RevisionId||p.Reference!=data.ReferenceRevision)||snapshot.Definitions!=data.DefinitionRevision)
            throw new MarketDataException("option_market_context","Option holdings require their exact market definition and reference revisions.");
        var options=positions.Select(p=>p.SeriesKey).Distinct().ToDictionary(key=>key,key=>new FuturesOptionInstrument(
            data.FuturesOptionSeries.SingleOrDefault(s=>s.Key==key)??throw new MarketDataException("option_definition",$"Option series {key.Code} is not in this market.")));
        if(positions.Any(p=>options[p.SeriesKey].Id!=p.OptionBinding))throw FuturesOptionPositions.Missing();
        var premiums=positions.Select(p=>p.Premium(options[p.SeriesKey].Series.Multiplier)).DistinctBy(p=>p.Id).ToImmutableDictionary(p=>p.Id);
        var cashTrades=positions.Select(p=>new Trade(p.Trade,p.Book.Id("id"),[new(p.PremiumBinding,premiums[p.PremiumBinding],new(p.PremiumQuantity,premiums[p.PremiumBinding].Currency))])).ToImmutableArray();
        var cashStates=await CashPaymentStore.Read(connection,catalog,frame,snapshot,cashTrades,ct);
        var unsettled=positions.Where(p=>cashStates[new(p.Trade,p.PremiumBinding)].Outstanding(snapshot).Numerator!="0").Select(p=>premiums[p.PremiumBinding]).DistinctBy(p=>p.Id).Where(p=>!p.Due(snapshot.ValuationAt)).ToArray();
        var held=positions.Where(p=>p.OpenLots!=default).Select(p=>options[p.SeriesKey]).ToArray();
        var calculate=await PrepareCalibration(connection,catalog,data,frame,snapshot,held,[..unsettled.Select(p=>p.Payment)],policy,ct,workers,businessDate,workerSurfaces,volatilityDynamics);
        return cancellation=>
        {
            var calibrations=calculate(cancellation);
            return new(){Bindings=calibrations.Bindings,Settlements=calibrations.Settlements,OptionFailures=calibrations.Failures,Premiums=premiums,
                PremiumFailures=calibrations.UncoveredPayments.ToImmutableDictionary(id=>id,_=>"discount_coverage"),Discounting=calibrations.Discounting,Snapshot=snapshot,CashStates=cashStates,
                VolSurfaceBindings=calibrations.VolSurfaceBindings};
        };
    }

    // Calibrates each distinct option series once from the unshocked base of the snapshot, in series-identity order. A
    // series-specific failure (expired, outside the discount curve, a missing curve or settlement, a settlement the solver
    // refuses) is kept against the series with its structured code; the first other failure fails the calibration. Each
    // currency's discounting covers the series' expiries and the co-discounted payments, which share that one context; a
    // payment the curve does not cover is returned by its side identity.
    // coDiscountedPayments exists so held premiums share each currency's one discount context with the options, as they always have.
    internal static async Task<FuturesOptionCalibrations> Calibrate(NpgsqlConnection connection,Guid catalog,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        IReadOnlyCollection<FuturesOptionInstrument> options,ImmutableArray<SidePaymentKey> coDiscountedPayments,FuturesOptionValuationPolicy policy,CancellationToken ct,
        DateOnly? businessDate=null,ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerSurfaces=null,
        string? volatilityDynamics=null)
        =>(await PrepareCalibration(connection,catalog,data,frame,snapshot,options,coDiscountedPayments,policy,ct,businessDate:businessDate,workerSurfaces:workerSurfaces,volatilityDynamics:volatilityDynamics))(ct);

    private static async Task<Func<CancellationToken,FuturesOptionCalibrations>> PrepareCalibration(NpgsqlConnection connection,Guid catalog,PreviewData data,InputFrame frame,MarketSnapshot snapshot,
        IReadOnlyCollection<FuturesOptionInstrument> options,ImmutableArray<SidePaymentKey> coDiscountedPayments,FuturesOptionValuationPolicy policy,CancellationToken ct,
        BlotterPricing.CalibrationWorkers? workers=null,DateOnly? businessDate=null,
        ImmutableDictionary<(Guid DefinitionRevisionId,VolSurfaceProductRef Product),WorkerBoundVolSurface>? workerSurfaces=null,
        string? volatilityDynamics=null)
    {
        ct.ThrowIfCancellationRequested();
        policy.Validate();
        var series=options.DistinctBy(o=>o.Id).OrderBy(o=>o.Id).ToArray();
        // A held series whose exercise style the policy names no model for fails the calculation, whatever else the series lacks.
        foreach(var option in series)_=policy.NumericalFor(option.Series);
        var live=series.Where(o=>snapshot.ValuationAt<o.Series.Terms.ExpiryAt).ToArray();
        var mappings=new Dictionary<ReferenceKey,CurrencyDiscountCurve?>();
        foreach(var currency in live.Select(o=>o.Currency).Concat(coDiscountedPayments.Select(p=>p.Currency)).Distinct())
            mappings.Add(currency,await SwapStore.CurrencyDefault(connection,catalog,data,frame,currency,ct));
        (Dictionary<Guid,string> Failures,ImmutableArray<Guid> UncoveredPayments,ImmutableDictionary<ReferenceKey,CurrencyDefaultDiscounting> Discounting,
            Dictionary<Guid,(CurveRequest Underlying,CurveRequest Settlement)> Requests,CurveBuild? Basis,List<FuturesOptionInstrument> Calibrated) BuildStage(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var failures=series.Where(o=>snapshot.ValuationAt>=o.Series.Terms.ExpiryAt).ToDictionary(o=>o.Id,_=>"option_expired");
            var uncoveredPayments=ImmutableArray.CreateBuilder<Guid>();
            var discounting=ImmutableDictionary.CreateBuilder<ReferenceKey,CurrencyDefaultDiscounting>();
            foreach(var (currency,mapping) in mappings)
            {
                ImmutableArray<SidePaymentKey> keys=[..live.Where(o=>o.Currency==currency).Select(o=>new SidePaymentKey(o.Id,0,o.Series.Terms.ExpiryAt,currency){Timing=ValueTimingKind.Instant}),
                    ..coDiscountedPayments.Where(p=>p.Currency==currency)];
                // A payment date the curve does not cover leaves out only the option or payment that owns it.
                discounting.Add(currency,CurrencyDefaultDiscounting.Covering(keys,snapshot,true,mapping,out var uncovered));
                foreach(var key in uncovered)
                    if(live.Any(o=>o.Id==key.SideId))failures[key.SideId]="discount_coverage";else uncoveredPayments.Add(key.SideId);
            }
            var covered=live.Where(o=>!failures.ContainsKey(o.Id)).ToArray();
            var requests=new Dictionary<Guid,(CurveRequest Underlying,CurveRequest Settlement)>();
            foreach(var option in covered)
            {
                try{requests[option.Id]=FuturesOptionPricing.Requests(data.Model,option.Series,policy.ObservationRole);}
                catch(MarketDataException error) when(error.Code is "option_settlement_missing" or "option_underlying_missing"){failures[option.Id]=error.Code;}
            }
            var (basis,unvalued)=ValuationStatus.BuildValued(selected=>data.Model.Build(snapshot,selected,cancellation),
                [..requests.Values.SelectMany(r=>new[]{r.Underlying,r.Settlement}).Distinct()]);
            var calibrated=new List<FuturesOptionInstrument>();
            foreach(var option in covered.Where(o=>requests.ContainsKey(o.Id)))
            {
                var (underlying,settlement)=requests[option.Id];
                // A curve without its value at the close is the series' missing underlying or settlement.
                static string? Missing(ImmutableDictionary<CurveRequest,string> unvalued,CurveRequest request,string code)=>
                    unvalued.TryGetValue(request,out var reason)?reason=="missing_observation"?code:reason:null;
                var reason=Missing(unvalued,underlying,"option_underlying_missing")??Missing(unvalued,settlement,"option_settlement_missing");
                if(reason is not null)failures[option.Id]=reason;else calibrated.Add(option);
            }
            return (failures,uncoveredPayments.ToImmutable(),discounting.ToImmutable(),requests,basis,calibrated);
        }
        // Under surface-backed valuation, resolve each live product's bound stored surface revision while the authorized
        // database connection is still active so Calculate remains pure CPU work off the connection.
        (Dictionary<Guid,string> Failures,ImmutableArray<Guid> UncoveredPayments,ImmutableDictionary<ReferenceKey,CurrencyDefaultDiscounting> Discounting,
            Dictionary<Guid,(CurveRequest Underlying,CurveRequest Settlement)> Requests,CurveBuild? Basis,List<FuturesOptionInstrument> Calibrated)? preSurface=null;
        Dictionary<ReferenceKey,BoundVolSurface>? boundSurfaces=null;
        var volSurfacePins=ImmutableArray.CreateBuilder<RetainedVolSurfaceBinding>();
        if(policy.ScenarioPolicy==FuturesOptionPricing.SurfaceBoundScenarioPolicy)
        {
            preSurface=BuildStage(ct);
            if(preSurface.Value.Calibrated.Count>0)
            {
                boundSurfaces=[];
                var effectiveDate=businessDate??frame.Time.Date;
                foreach(var productGroup in preSurface.Value.Calibrated.GroupBy(o=>o.Series.Product)
                    .OrderBy(g=>g.Key.Revision.CatalogId).ThenBy(g=>g.Key.Revision.RevisionId).ThenBy(g=>g.Key.Code,StringComparer.Ordinal))
                {
                    var productKey=productGroup.Key;
                    var requiredSolver=policy.NumericalFor(productGroup.First().Series);
                    if(productGroup.Any(o=>policy.NumericalFor(o.Series)!=requiredSolver))
                        throw new MarketDataException("vol_surface_solver_policy",$"Option product '{productKey.Code}' carries conflicting exercise-style solver policies.");
                    var productRef=new VolSurfaceProductRef(productKey.Revision.CatalogId,productKey.Revision.RevisionId,productKey.Code);
                    var (surface,pin)=await VolSurfaceBindingStore.ResolveBoundSurface(connection,catalog,data,frame,snapshot,effectiveDate,
                        productRef,requiredSolver,workerSurfaces,ct);
                    if(volatilityDynamics==VolSurfaceDynamics.StickyMoneynessModel&&surface.TransportWingRule is null)
                        throw new MarketDataException("vol_dynamics_wing_rule_missing",VolSurfaceBindingStore.Refusal("vol_dynamics_wing_rule_missing"));
                    boundSurfaces.Add(productKey,surface);
                    volSurfacePins.Add(pin);
                }
            }
        }
        var retainedPins=volSurfacePins.ToImmutable();
        return Calculate;
        FuturesOptionCalibrations Calculate(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            var (failures,uncoveredPayments,discounting,requests,basis,calibrated)=preSurface??BuildStage(cancellation);
            // Each series calibrates independently from the same immutable base, so the series run in parallel. Every outcome,
            // failures included, is kept in series-identity order; the first failure that is not one series' own then fails the
            // calibration, exactly as a sequential pass in that order would, and never as a parallel AggregateException.
            (FuturesOptionInstrument Option,FuturesOptionMarketBinding? Binding,Exception? Error) CalibrateOne(FuturesOptionInstrument option)
            {
                try
                {
                    var binding=boundSurfaces is not null
                        ?FuturesOptionPricing.PrepareFromSurface(option,basis!,snapshot,discounting[option.Currency],policy.ObservationRole,
                            policy.NumericalFor(option.Series),policy.FallbackDeclaredFor(option.Series),boundSurfaces[option.Series.Product],cancellation)
                        :Bind(option,basis!,snapshot,discounting[option.Currency],policy,cancellation);
                    return(option,binding,null);
                }
                catch(Exception error){return(option,null,error);}
            }
            var outcomes=workers is null?calibrated.AsParallel().AsOrdered().Select(CalibrateOne).ToArray():
                workers.Select(calibrated.ToArray(),CalibrateOne,cancellation);
            if(outcomes.FirstOrDefault(o=>o.Error is {} error&&!(error is MarketDataException known&&FuturesOptionMarket.Excludable(known.Code))).Error is {} failure)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
            var bindings=ImmutableDictionary.CreateBuilder<Guid,FuturesOptionMarketBinding>();
            var settlements=ImmutableDictionary.CreateBuilder<Guid,ExactDecimal>();
            foreach(var (option,binding,error) in outcomes)
            {
                if(error is MarketDataException excluded){failures[option.Id]=excluded.Code;continue;}
                bindings.Add(option.Id,binding!);
                settlements.Add(option.Id,basis!.Values.Single(v=>v.Request==requests[option.Id].Settlement).Price.Value);
            }
            return new(bindings.ToImmutable(),settlements.ToImmutable(),failures.ToImmutableDictionary(),uncoveredPayments,discounting,
                basis,requests.ToImmutableDictionary()){VolSurfaceBindings=retainedPins};
        }
    }

    // Calibrates one series under the model the policy selects for its stated exercise style.
    internal static FuturesOptionMarketBinding Bind(FuturesOptionInstrument option,CurveBuild basis,MarketSnapshot snapshot,ISideDiscounting discounting,
        FuturesOptionValuationPolicy policy,CancellationToken ct)=>FuturesOptionPricing.Prepare(option,basis,snapshot,discounting,policy.ObservationRole,
            policy.NumericalFor(option.Series),policy.FallbackDeclaredFor(option.Series),ct);

    // The Blotter's base values of the held option and premium bindings, by trade and binding, through the same connected
    // valuation a portfolio risk run uses, under the option policy its convention states.
    internal static async Task<(FuturesOptionMarket Market,ImmutableDictionary<(Guid Trade,Guid Binding),ExactMoney> Values)> Values(NpgsqlConnection connection,
        PreviewDatabase database,PreviewData data,InputFrame frame,ImmutableArray<FuturesOptionPosition> positions,CancellationToken ct)
    {
        var prepared=await PrepareValues(connection,database,data,frame,positions,ct);
        return await CompleteValues(connection,database,data,frame,positions,prepared,prepared.Calculate(ct),ct);
    }

    internal sealed record PreparedValues(ScheduleContext Context,MarketSnapshot Snapshot,Func<CancellationToken,FuturesOptionMarket> Calculate);
    internal static async Task<PreparedValues> PrepareValues(NpgsqlConnection connection,PreviewDatabase database,PreviewData data,InputFrame frame,
        ImmutableArray<FuturesOptionPosition> positions,CancellationToken ct,BlotterPricing.CalibrationWorkers? workers=null)
    {
        if(frame.ContextId is not {} contextId)throw new MarketDataException("option_market_context","Option values require the certified calculation context.");
        var context=PinnedContext.Exact((await new KnowledgeResolver(database.Manifest.CatalogId).Read(connection,contextId,ct)).Context);
        var snapshot=MarketSnapshotBinding.Bind(data.Snapshot(frame),contextId,SchedulePreview.ParseAt(context.KnownAt));
        return new(context,snapshot,await PrepareCalculation(connection,database.Manifest.CatalogId,data,frame,snapshot,positions,FuturesOptionValuationPolicy.Release2,ct,workers));
    }

    internal static async Task<(FuturesOptionMarket Market,ImmutableDictionary<(Guid Trade,Guid Binding),ExactMoney> Values)> CompleteValues(NpgsqlConnection connection,
        PreviewDatabase database,PreviewData data,InputFrame frame,ImmutableArray<FuturesOptionPosition> positions,PreparedValues inputs,FuturesOptionMarket market,CancellationToken ct)
    {
        var (context,snapshot,_)=inputs;
        if(market.Portfolio(positions) is not {} portfolio)return(market,ImmutableDictionary<(Guid,Guid),ExactMoney>.Empty);
        var dependencies=portfolio.Declare(snapshot).SelectMany(c=>c.Dependencies).Distinct().ToImmutableArray();
        var prepared=await CustomCurves.PrepareMarket(connection,database,data,frame,snapshot,context,portfolio.Instruments,dependencies,
            CustomCurves.MarketPreparation.ValuationDependencies,ct);
        var run=RiskEngine.CalculateExact(RiskEngine.PrepareConnected(prepared.Valuation,prepared.Bindings,[portfolio],prepared.Authority,ct),
            [],RiskEngine.ExactNumericalPolicy,ct,RiskDetail.Holdings);
        return(market,run.Groups.Single().BasePositions.ToImmutableDictionary(p=>(p.TradeId,p.BindingId),p=>p.Value));
    }
}
