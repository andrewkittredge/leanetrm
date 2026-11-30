using System.Collections.Immutable;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;

internal static class IntervalParallelChecks
{
    internal static void Run()
    {
        OrderedCalculationChecks.Run();
        // Quarter-hour rows cross the parallel preparation threshold while
        // retaining the independent 721-hour DST price oracle.
        var f = new PpaAcceptanceFixture(15);
        var original=f.Physical();var payment=(FixedSide)original.Memberships[1].Side;
        var changedPayment=new FixedSide(Guid.NewGuid(),payment.Terms,new FlatPrice(new(ExactDecimal.Parse("41"),f.EnergyPrice)),
            SyntheticSideCalendars.Interval(payment.Terms,false));
        var shared=new PpaInstrument(Guid.NewGuid(),f.Definitions,f.Reference,
            original.Memberships.SetItem(1,original.Memberships[1] with{Side=changedPayment}),false,PpaInstrument.Implementation);
        var retained=new RetainedSideSchedules.ReadScope();
        var instruments = new[]{original,shared,f.WithCertificate(),f.Physical(volume:true)}.Select(instrument=>retained.Attach(instrument,
            instrument.Sides.ToDictionary(member=>member.Side.Id,member=>ScheduleDefinitionCompiler.Generate(member.Side)))).ToImmutableArray();
        if(!ReferenceEquals(instruments[0].Memberships[0].Side.RetainedPlan,instruments[1].Memberships[0].Side.RetainedPlan))
            throw new Exception("The concurrency fixture must share one exact retained Side schedule.");
        var coverage = new DeliveryCoverage(f.From, f.To);
        var discount = new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted);
        foreach (var started in new[] { false, true })
        {
            var at = started ? f.To.AddDays(11) : f.From.AddDays(-2);
            var market = f.Market(at, actuals: hour => hour.Start < at ? "45" : null);
            var serialInputs = f.Prepare(market, instruments, meter:started?f.Meter(_=>"50"):null);
            var scenario=started?market.Model.Scenarios(market.Build,[market.Bumps["synthetic_energy"]]).Single().Up:market.Build;
            IntervalValuationRequest[] requests = [new(instruments[0], coverage, discount), new(instruments[1], coverage, discount),
                new(instruments[0], coverage, discount), new(instruments[2], coverage, discount), new(instruments[3], coverage, discount)];
            var directSession=serialInputs.Session(scenario);
            var direct=requests.Select(request=>directSession.Value(request.Instrument,request.Coverage,request.Discounting)).ToArray();
            if(started&&directSession.FrozenResolver.Resolved==0)throw new Exception("The delivered workload must exercise frozen-price admission.");
            var serial = IntervalValuationBatch.Value(serialInputs, scenario, [..requests], 1);
            for(var index=0;index<serial.Length;index++)
                if(Projection(serial[index])!=Projection(direct[index]))throw new Exception("Batching changed direct serial valuation.");
            if (!started && serial[0].PresentValue.ToMoney().Amount.ToString() != "1442")
                throw new Exception("721 DST hours at an independent two-unit margin must value to 1442.");
            foreach (var degree in new[] { 1, 2, 4 })
            {
                var inputs = IntervalValuationInputs.Prepare(serialInputs.Reference, serialInputs.Read, instruments, market.Build,
                    serialInputs.KnownAt, serialInputs.KnowledgeContext, serialInputs.KnowledgePolicy, serialInputs.Policy, "ppa_coverage_v1",
                    serialInputs.DetailMonths, serialInputs.Receipt.RequestedCoverage, degree);
                var values = IntervalValuationBatch.Value(inputs, scenario, [..requests], degree);
                var measures = IntervalValuationBatch.Measures(inputs, scenario, [..requests], degree);
                if(measures.Length!=requests.Length)throw new Exception("Every binding must retain its detached measures in input order.");
                if(!ReferenceEquals(measures[0],measures[2]))throw new Exception("Repeated bindings must reuse their detached unit measures.");
                for(var index=0;index<measures.Length;index++)
                    if(JsonSerializer.Serialize(Measures(measures[index]))!=JsonSerializer.Serialize(Measures(ValueMeasures.From(direct[index]))))
                        throw new Exception($"Detached degree {degree} changed exact measures, detail or period evidence at binding {index}.");
                if (!ReferenceEquals(values[0], values[2])) throw new Exception("Repeated positions must reuse their complete unit valuation.");
                if (inputs.PriceIntervalInspections != serialInputs.PriceIntervalInspections)
                    throw new Exception("Parallel preparation must inspect each price interval only once.");
                for (var index = 0; index < values.Length; index++)
                    if (Projection(values[index]) != Projection(serial[index]))
                        throw new Exception($"Parallel degree {degree} changed the exact result or evidence at position {index}.");
            }
        }
        Console.WriteLine("PASS parallel PPA: exact values, evidence, DST, frozen-price overlap, input order and duplicate-unit reuse at degrees 1/2/4");
        foreach(var detached in new[]{false,true})
        {
            void Calculate(IntervalValuationInputs inputs,CurveBuild scenario,ImmutableArray<IntervalValuationRequest> requests,int degree,CancellationToken cancellation=default)
            {
                if(detached)IntervalValuationBatch.Measures(inputs,scenario,requests,degree,cancellation);
                else IntervalValuationBatch.Value(inputs,scenario,requests,degree,cancellation);
            }
            var prepared = f.Prepare(f.Market(f.From.AddDays(-2)), instruments);
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            try
            {
                Calculate(prepared, prepared.BaseMarket, [new(instruments[0], coverage, discount)], 4, cancelled.Token);
                throw new Exception("A cancelled batch must not return values.");
            }
            catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
            Console.WriteLine("PASS parallel PPA: a cancelled request returns no financial result");
            var priced=ImmutableArray.Create(f.Physical(discounting:true),f.Physical("41",discounting:true));
            var pricedMarket=f.Market(f.From.AddDays(-2));var bounded=f.Prepare(pricedMarket,priced);
            var changing=Enumerable.Range(0,180).SelectMany(index=>priced.Select(instrument=>new IntervalValuationRequest(instrument,coverage,
                new ExplicitDiscounting(ExactDecimal.Parse("0."+(500000+index)),DiscountFactorSource.Explicit)))).ToImmutableArray();
            try
            {
                Calculate(bounded,pricedMarket.Build,changing,2);
                throw new Exception("Different resolved factors must consume the whole-request unit-work budget.");
            }
            catch(MarketDataException error)when(error.Code=="ppa_size") { }
            Console.WriteLine("PASS parallel PPA: factor-distinct unit calculations share one aggregate work limit");
            var firstFailure=new FailureDiscounting("earlier_binding");var laterFailure=new FailureDiscounting("later_binding");
            try
            {
                Calculate(prepared,prepared.BaseMarket,
                    [new(instruments[0],coverage,discount),new(instruments[1],coverage,firstFailure),new(instruments[0],coverage,laterFailure)],2);
                throw new Exception("An interleaved failure must refuse the complete result.");
            }
            catch(MarketDataException error)when(error.Code=="earlier_binding") { }
            Console.WriteLine("PASS parallel PPA: interleaved A1/B1/A2 failures retain original binding order");
            var busyInstruments=Enumerable.Range(0,64).Select(index=>f.Physical((40+index).ToString(System.Globalization.CultureInfo.InvariantCulture))).ToImmutableArray();
            var busyMarket=f.Market(f.From.AddDays(-2));var busyInputs=f.Prepare(busyMarket,busyInstruments);
            using var admitted=new ManualResetEventSlim();using var stop=new CancellationTokenSource();var resolved=0;
            var observed=new ObservedDiscounting(discount,()=>{if(Interlocked.Increment(ref resolved)==busyInstruments.Length)admitted.Set();});
            var running=Task.Run(()=>Calculate(busyInputs,busyMarket.Build,
                [..busyInstruments.Select(instrument=>new IntervalValuationRequest(instrument,coverage,observed))],2,stop.Token));
            try
            {
                if(!admitted.Wait(TimeSpan.FromSeconds(5)))throw new Exception("The calculation did not finish input admission.");
                Thread.Sleep(25);
                if(running.IsCompleted)throw new Exception("The cancellation workload must still be pricing after input admission.");
            }
            finally{stop.Cancel();}
            try{running.WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();throw new Exception("Mid-flight cancellation returned financial values.");}
            catch(OperationCanceledException)when(stop.IsCancellationRequested){}
            Console.WriteLine("PASS parallel PPA: mid-flight cancellation after admission drains the running calculation");
        }
    }
    private sealed class FailureDiscounting(string code):ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> keys,MarketSnapshot snapshot)=>throw new MarketDataException(code,code);
    }
    private sealed class ObservedDiscounting(ISideDiscounting inner,Action observed):ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> keys,MarketSnapshot snapshot)
        {var result=inner.Resolve(keys,snapshot);observed();return result;}
    }
    private static string Projection(InstrumentValuation value) => JsonSerializer.Serialize(new
    {
        value.InstrumentId, value.ScenarioId, value.NumericalPolicy,
        pv = value.PresentValue.ToExactString(),
        measures = Measures(ValueMeasures.From(value)),
        sides = value.Sides.Select(side =>
        {
            var receipt=((IntervalSideValuation)side.Value).Receipt;
            return new {receipt.Instrument,receipt.Side,receipt.Slot,receipt.Coverage,receipt.Shock,receipt.Model,receipt.NumericalPolicy,
                receipt.ScheduleGraphManifest,receipt.ScheduleScenario,receipt.RetainedScheduleManifest,
                receipt.Inputs.Definitions,receipt.Inputs.Reference,receipt.Inputs.Snapshot,receipt.Inputs.ValuationAt,
                receipt.Inputs.KnownAt,receipt.Inputs.KnowledgeContext,receipt.Inputs.KnowledgePolicy,receipt.Inputs.Pending,
                factors=receipt.Factors.Select(factor=>new {factor.Payment,factor.Source,value=factor.DiscountFactor.ToString(),factor.Snapshot.Id})};
        })
    });
    private static object Measures(ValueMeasureSet measures)=>new
    {
        pv=measures.ValueExcludingOverdue.ToExactString(),complete=measures.CompletePv?.ToExactString(),measures.UnavailableReason,
        known=measures.OverdueKnownBalance.ToExactString(),estimated=measures.OverdueEstimated.ToExactString(),
        realisedCash=measures.RealisedCash.ToExactString(),delivered=measures.RealisedDeliveryValue.ToExactString(),
        holding=measures.EstimatedHoldingValue.ToExactString(),modeled=measures.ModeledFromFrozenAnchor.ToExactString(),
        measures.Periods,
        rows=measures.Rows.Select(row=>new {row.SideId,row.NativeSlot,row.NativeInterval,row.Quantity,row.QuantityState,row.Stage,
            row.QuantityLineage,row.CapacityVersions,row.PriceComponents,row.Amount,row.Coefficient,row.DateRule,row.ValueAt,
            row.PresentValue,row.RowClass,row.Lifecycle,row.Coverage,row.UnavailableReason})
    };
}
