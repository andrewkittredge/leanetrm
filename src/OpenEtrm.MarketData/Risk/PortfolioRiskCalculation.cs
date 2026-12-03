using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Risk;

public static partial class RiskEngine
{
    private sealed record PortfolioRiskMeasurement(ImmutableArray<ExactRiskBookTotal> Totals,
        ImmutableArray<ExactRiskPositionResult> Positions,int UpPricerCalls,int DownPricerCalls);
    private sealed record PortfolioVolatilityMeasurement(ImmutableArray<ExactVolatilityRiskBookTotal> Totals,
        ImmutableArray<ExactVolatilityRiskPositionResult> Positions,int UpPricerCalls,int DownPricerCalls);

    // One execution path values declared instruments, applies external quantities
    // and measures finite differences. Coordinate adapters supply immutable
    // scenario providers and retain their own typed receipts and work evidence.
    private sealed class PortfolioRiskCalculation
    {
        private readonly PreparedValuationEnvironment market;
        private readonly ImmutableArray<ValuationPortfolio> portfolios;
        private readonly ImmutableArray<ImmutableArray<UnitPricingContract>> contracts;
        private readonly RiskDetail detail;
        internal PortfolioValue[] Bases{get;}
        internal int[] Calls{get;}
        internal int[] Applications{get;}
        internal IntervalWorkCount[] IntervalWork{get;}
        internal sealed class IntervalWorkCount
        {
            internal int Sides,Resolved,Reused,Calibrated,ReusedBlocks;
            internal long Rows,GraphNodes,GraphReused;
            internal void Add(IntervalValuationSession? session)
            {
                if(session is null)return;
                Sides+=session.UniqueSideCalculations;Rows+=session.RowEvaluations;
                GraphNodes+=session.GraphEvaluatedNodes;GraphReused+=session.GraphReusedReads;
                Resolved+=session.Resolver.Resolved;Reused+=session.Resolver.ReusedMonths;
                Calibrated+=session.Resolver.CalibratedBlocks;ReusedBlocks+=session.Resolver.ReusedBlocks;
            }
        }
        internal PortfolioRiskCalculation(PreparedValuationEnvironment market,ImmutableArray<ValuationPortfolio> portfolios,
            ImmutableArray<ImmutableArray<UnitPricingContract>> contracts,RiskDetail detail,CancellationToken cancellation)
        {
            this.market=market;this.portfolios=portfolios;this.contracts=contracts;this.detail=detail;
            Bases=portfolios.Select((portfolio,n)=>portfolio.PV(market,contracts[n],ct:cancellation,detail:detail)).ToArray();
            Calls=Bases.Select(value=>value.UnitValuations).ToArray();
            Applications=Bases.Select(value=>value.QuantityApplications).ToArray();
            IntervalWork=Bases.Select(value=>{var work=new IntervalWorkCount();work.Add(value.IntervalSession);work.Sides+=value.SideCalculations;return work;}).ToArray();
        }
        internal PortfolioRiskMeasurement[] Measure(PreparedValuationEnvironment upMarket,PreparedValuationEnvironment downMarket,
            ExactDecimal size,PriceUnit unit,CancellationToken cancellation)
        {
            var upValues=Evaluate(upMarket,cancellation);var downValues=Evaluate(downMarket,cancellation);
            var measured=new PortfolioRiskMeasurement[portfolios.Length];
            for(var group=0;group<portfolios.Length;group++)
            {
                cancellation.ThrowIfCancellationRequested();
                var portfolio=portfolios[group];var basis=Bases[group];
                var up=upValues[group];var down=downValues[group];
                var values=MeasurePortfolio(portfolio,basis,up,down,size,unit,detail,cancellation);
                measured[group]=new(values.Totals,values.Positions,up.UnitValuations,down.UnitValuations);
            }
            cancellation.ThrowIfCancellationRequested();
            return measured;
        }
        internal PortfolioVolatilityMeasurement[] MeasureVolatility(PreparedValuationEnvironment upMarket,PreparedValuationEnvironment downMarket,
            ConnectedVolatilityBump bump,CancellationToken cancellation)
        {
            var upValues=Evaluate(upMarket,cancellation);var downValues=Evaluate(downMarket,cancellation);
            var measured=new PortfolioVolatilityMeasurement[portfolios.Length];
            for(var group=0;group<portfolios.Length;group++)
            {
                cancellation.ThrowIfCancellationRequested();
                var portfolio=portfolios[group];var basis=Bases[group];
                var up=upValues[group];var down=downValues[group];
                var values=MeasureVolatilityPortfolio(portfolio,basis,up,down,bump,detail,cancellation);
                measured[group]=new(values.Totals,values.Positions,up.UnitValuations,down.UnitValuations);
            }
            cancellation.ThrowIfCancellationRequested();
            return measured;
        }
        internal PortfolioValue[] Evaluate(PreparedValuationEnvironment scenario,CancellationToken cancellation)
        {
            var values=new PortfolioValue[portfolios.Length];
            for(var group=0;group<portfolios.Length;group++)
            {
                cancellation.ThrowIfCancellationRequested();
                var value=portfolios[group].PV(scenario,contracts[group],market,Bases[group],cancellation,detail);
                values[group]=value;
                IntervalWork[group].Add(value.IntervalSession);IntervalWork[group].Sides+=value.SideCalculations;
                Calls[group]+=value.UnitValuations;Applications[group]+=value.QuantityApplications;
            }
            cancellation.ThrowIfCancellationRequested();return values;
        }
    }
    private static ImmutableArray<ExactRiskPositionValue> BasePositions(ValuationPortfolio portfolio,PortfolioValue value,RiskDetail detail)=>
        detail==RiskDetail.Books?[]:portfolio.Positions.Select((position,n)=>new ExactRiskPositionValue(position.TradeId,position.BindingId,position.BookId,position.ValuationId,value.Positions[n]){UnassessedDays=value.PositionUnassessedDays[n],Owner=position.Owner,Components=value.PositionComponents[n],Entries=value.PositionEntries[n],ExerciseGroups=value.PositionExerciseGroups[n],GroupValues=value.PositionGroupValues[n],QuantitySwing=value.PositionQuantitySwings[n]}).ToImmutableArray();
    // A position's components under the base and both scenarios, paired by name; the scenarios must name exactly the base's parts.
    private static ImmutableArray<ComponentRiskValues> Paired(ImmutableArray<ValueComponent> basis,ImmutableArray<ValueComponent> up,ImmutableArray<ValueComponent> down)
    {
        ExactMoney Named(ImmutableArray<ValueComponent> scenario,string name)=>scenario.SingleOrDefault(c=>c.Name==name)?.Value??
            throw new MarketDataException("valuation_components","Every scenario must state the same named value components as the base.");
        if(up.Length!=basis.Length||down.Length!=basis.Length)
            throw new MarketDataException("valuation_components","Every scenario must state the same named value components as the base.");
        return [..basis.Select(c=>new ComponentRiskValues(c.Name,c.Value,Named(up,c.Name),Named(down,c.Name)))];
    }
    private static ImmutableArray<EntryRiskValues> PairedEntries(ImmutableArray<InstrumentEntryValue> basis,ImmutableArray<InstrumentEntryValue> up,ImmutableArray<InstrumentEntryValue> down)
    {
        if(!basis.Select(e=>e.Slot).SequenceEqual(up.Select(e=>e.Slot)) || !basis.Select(e=>e.Slot).SequenceEqual(down.Select(e=>e.Slot)))
            throw new MarketDataException("valuation_entries","Every scenario must retain the same ordered Instrument entries.");
        return [..basis.Select((entry,n) => new EntryRiskValues(entry.Slot, entry.Value, up[n].Value, down[n].Value)
        {
            UnassessedDays = entry.UnassessedDays, MissingAssessments = entry.MissingAssessments,
            UpMissingAssessments = up[n].MissingAssessments, DownMissingAssessments = down[n].MissingAssessments
        })];
    }
    private static ImmutableArray<ExerciseGroupRiskValues> PairedExerciseGroups(ImmutableArray<ExerciseGroupContribution> basis,
        ImmutableArray<ExerciseGroupContribution> up, ImmutableArray<ExerciseGroupContribution> down)
    {
        if (basis.Length != up.Length || basis.Length != down.Length || basis.Where((g, n) => g.Group != up[n].Group || g.Group != down[n].Group).Any())
            throw new MarketDataException("valuation_entries", "Every scenario must retain the same ordered exercise groups.");
        return [..basis.Select((group, n) => new ExerciseGroupRiskValues(group.Group, group.Value, up[n].Value, down[n].Value))];
    }
    private static (ImmutableArray<ExactRiskBookTotal> Totals,ImmutableArray<ExactRiskPositionResult> Positions) MeasurePortfolio(
        ValuationPortfolio portfolio,PortfolioValue basis,PortfolioValue up,PortfolioValue down,ExactDecimal size,PriceUnit unit,RiskDetail detail,CancellationToken cancellation)
    {
        var totals=ImmutableArray.CreateBuilder<ExactRiskBookTotal>(basis.Totals.Length);
        for(var n=0;n<basis.Totals.Length;n++)
        {
            cancellation.ThrowIfCancellationRequested();var value=basis.Totals[n];
            totals.Add(new(value.BookId,ExactRepricing.Measure(value.Value,up.Totals[n].Value,down.Totals[n].Value,size,unit)){UnassessedDays=value.UnassessedDays});
        }
        var positions=ImmutableArray.CreateBuilder<ExactRiskPositionResult>(detail==RiskDetail.Books?0:portfolio.Positions.Length);
        for(var n=0;detail!=RiskDetail.Books&&n<portfolio.Positions.Length;n++)
        {
            cancellation.ThrowIfCancellationRequested();var position=portfolio.Positions[n];
            positions.Add(new(position.TradeId,position.BindingId,position.BookId,position.ValuationId,
                ExactRepricing.Measure(basis.Positions[n],up.Positions[n],down.Positions[n],size,unit))
                {UnassessedDays=basis.PositionUnassessedDays[n],Owner=position.Owner,Components=Paired(basis.PositionComponents[n],up.PositionComponents[n],down.PositionComponents[n]),Entries=PairedEntries(basis.PositionEntries[n],up.PositionEntries[n],down.PositionEntries[n]),
                    QuantitySwing=basis.PositionQuantitySwings[n] is {} swing?(swing,up.PositionQuantitySwings[n]!,down.PositionQuantitySwings[n]!):null,
                    GroupValues=basis.PositionGroupValues[n].IsEmpty?null:new(basis.PositionGroupValues[n],up.PositionGroupValues[n],down.PositionGroupValues[n]),
                    ExerciseGroups=PairedExerciseGroups(basis.PositionExerciseGroups[n],up.PositionExerciseGroups[n],down.PositionExerciseGroups[n])});
        }
        return(totals.MoveToImmutable(),positions.MoveToImmutable());
    }
    private static readonly ExactDecimal VolatilityPoint=ExactDecimal.Parse("0.01");
    private static readonly ExactDecimal Two=ExactDecimal.Parse("2");
    private static ExactVolatilityRiskValues MeasureVolatilityValues(ExactMoney b,ExactMoney u,ExactMoney d,ConnectedVolatilityBump bump)=>
        new(b,u,d,u.Subtract(b),d.Subtract(b),
            new(bump.Measure,u.Subtract(d).Scale(VolatilityPoint).DivideBy(Two).DivideBy(bump.Size),bump.FactorUnit,VolatilityPoint));
    private static (ImmutableArray<ExactVolatilityRiskBookTotal> Totals,ImmutableArray<ExactVolatilityRiskPositionResult> Positions) MeasureVolatilityPortfolio(
        ValuationPortfolio portfolio,PortfolioValue basis,PortfolioValue up,PortfolioValue down,ConnectedVolatilityBump bump,RiskDetail detail,CancellationToken cancellation)
    {
        var totals=ImmutableArray.CreateBuilder<ExactVolatilityRiskBookTotal>(basis.Totals.Length);
        for(var n=0;n<basis.Totals.Length;n++)
        {
            cancellation.ThrowIfCancellationRequested();var value=basis.Totals[n];
            totals.Add(new(value.BookId,MeasureVolatilityValues(value.Value,up.Totals[n].Value,down.Totals[n].Value,bump)){UnassessedDays=value.UnassessedDays});
        }
        var positions=ImmutableArray.CreateBuilder<ExactVolatilityRiskPositionResult>(detail==RiskDetail.Books?0:portfolio.Positions.Length);
        for(var n=0;detail!=RiskDetail.Books&&n<portfolio.Positions.Length;n++)
        {
            cancellation.ThrowIfCancellationRequested();var position=portfolio.Positions[n];
            positions.Add(new(position.TradeId,position.BindingId,position.BookId,position.ValuationId,
                MeasureVolatilityValues(basis.Positions[n],up.Positions[n],down.Positions[n],bump))
                {UnassessedDays=basis.PositionUnassessedDays[n],Owner=position.Owner,Components=Paired(basis.PositionComponents[n],up.PositionComponents[n],down.PositionComponents[n]),Entries=PairedEntries(basis.PositionEntries[n],up.PositionEntries[n],down.PositionEntries[n]),
                    QuantitySwing=basis.PositionQuantitySwings[n] is {} swing?(swing,up.PositionQuantitySwings[n]!,down.PositionQuantitySwings[n]!):null,
                    GroupValues=basis.PositionGroupValues[n].IsEmpty?null:new(basis.PositionGroupValues[n],up.PositionGroupValues[n],down.PositionGroupValues[n]),
                    ExerciseGroups=PairedExerciseGroups(basis.PositionExerciseGroups[n],up.PositionExerciseGroups[n],down.PositionExerciseGroups[n])});
        }
        return(totals.MoveToImmutable(),positions.MoveToImmutable());
    }
}
