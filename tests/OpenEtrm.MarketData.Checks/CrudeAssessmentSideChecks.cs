using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Crude;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Risk;

internal static class CrudeAssessmentSideChecks
{
    static ExactDecimal D(string s)=>ExactDecimal.Parse(s);
    static void Equal(ExactMoney amount,string value)
    {if(amount.ToExactString()!=value)throw new Exception($"Expected {value}, got {amount.ToExactString()}.");}
    static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception($"Expected {code}.");}
    public static void Run(Action<SidedInstrument,SideValuationContext>? inspect=null)
    {
        var definitions=new DefinitionRevision(Guid.NewGuid(),Guid.NewGuid());var references=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string s)=>new(references,s);
        var month=new DateOnly(2041,1,1);var end=month.AddMonths(1);
        var quote=new QuoteSpecification(R("assessment_quote"),QuoteKind.Outright,R("currency"),R("volume"),D("1"),D("0.001"),D("0.001"),D("-1000"),D("1000"));
        var quantity=new QuantitySpecification(quote.Quantity,R("commodity"),R("standard_volume"),R("barrel_unit"),R("volume"));
        var actual=new MarketContract(new(definitions,Guid.NewGuid()),ContractKind.Forward,month,end,new(2041,2,1,0,0,0,TimeSpan.Zero),null);
        var forecast=actual with{Key=new(definitions,Guid.NewGuid())};
        var physicalContract=actual with{Key=new(definitions,Guid.NewGuid())};
        var aSeries=new SeriesKey(definitions,Guid.NewGuid());var fSeries=new SeriesKey(definitions,Guid.NewGuid());
        var physicalSeries=new SeriesKey(definitions,Guid.NewGuid());
        Curve Direct(string code,MarketContract contract)=>new(new(definitions,code),quote.Key,R("location"),R("shape"),new(SettlementKind.Index,R("index"),null),
            CurveRule.Direct,[contract.Key],[],ObservationRole.TraderMark,R("source"),null);
        var aCurve=Direct("assessment",actual);var fCurve=Direct("forecast",forecast);
        var physicalCurve=Direct("physical_mark",physicalContract);
        var model=new CurveModel(definitions,references,[quantity],[quote],[actual,forecast,physicalContract],[aCurve,fCurve,physicalCurve],[],[],
            [new(aSeries,actual.Key,quote.Key,null),new(fSeries,forecast.Key,quote.Key,null),new(physicalSeries,physicalContract.Key,quote.Key,null)]);
        var clock=PowerClock.Capture(TimeZoneInfo.Utc).CaptureForDelivery(month,end);
        var publication=new AssessmentPublicationTime(R("publication_clock"),clock.Rules,clock.Fingerprint,new TimeOnly(12,0));
        var calendar=new CalendarDefinition(R("assessment_days"),month,end,0,[..Enumerable.Range(5,26).Select(n=>new CalendarException(month.AddDays(n),false))],CalendarDefinition.Implementation);
        var calendarPolicy=new SideCalendarPolicy(CalendarBinding.Owned(new(R("delivery_days"),month,end,0,[],CalendarDefinition.Implementation)),
            CalendarBinding.Owned(calendar),CalendarBinding.Owned(new(R("payment_days"),month,end.AddMonths(1),0,[],CalendarDefinition.Implementation)),SideCalendarPolicy.Implementation);
        ContractObservationLookup Source(int n,Curve curve,MarketContract contract,SeriesKey series)
        {
            var day=month.AddDays(n);var at=publication.At(day);
            return new(new(curve.Key,contract.Key),contract,quote,new(n,day,day.AddDays(1),at),at,R("source"),series,ObservationRole.TraderMark,
                ContractObservationExpiry.RequireLive,ContractObservationLookup.SupportedImplementation);
        }
        var lookups=Enumerable.Range(0,5).Select(n=>new AssessmentPriceLookup(Source(n,aCurve,actual,aSeries),Source(n,fCurve,forecast,fSeries),AssessmentPriceLookup.Implementation)).ToImmutableArray();
        var from=new DateTimeOffset(2041,1,10,0,0,0,TimeSpan.Zero);var to=from.AddDays(2);
        var side=new CrudeAssessmentSide(Guid.NewGuid(),quote,month,publication,lookups,new(D("2"),quote),from,to,new(D("75"),quote),to.AddDays(3),to.AddDays(8),calendarPolicy);
        var physicalMarket=new CurveRequest(physicalCurve.Key,physicalContract.Key);
        var assignment=new CrudeValuationAssignment(R("physical_assignment"),quantity.Commodity,R("grade"),new(R("facility"),R("custody")),quantity,R("delivery_clock"),D("60"),"fahrenheit",
            PriceSettlementSelection.CurveTarget(R("index")),quote,new(physicalMarket,physicalContract),new(R("index"),quote.Key,month,end,new(2041,1,31,12,0,0,TimeSpan.Zero),physicalSeries, R("source"),IndexFixing.SupportedImplementation));
        var delivery=new PhysicalCrudeSide(Guid.NewGuid(),assignment,from,to,default,new(calendarPolicy.Delivery,CalendarBinding.NotApplicable(),CalendarBinding.NotApplicable(),SideCalendarPolicy.Implementation));
        var purchase=new IndexedCrudePurchaseInstrument(Guid.NewGuid(),delivery,side,null,null);
        Reject("crude_assessment_terms",()=>new CrudeAssessmentSide(Guid.NewGuid(),quote,month,publication,lookups.RemoveAt(1),new(D("2"),quote),from,to,new(D("75"),quote),to.AddDays(3),to.AddDays(8),calendarPolicy));
        var definition=ScheduleDefinitionCompiler.Generate(side);var bytes=BookedSideProgram.Compile(definition).Write();
        Reject("side_schedule_program",()=>BookedSideProgram.Compile(new(definition.SideId,"fixed",definition.EconomicIdentity,definition.PricingBindingIdentity,
            definition.SchemaVersion,definition.GeneratorVersion,definition.Rows,definition.Edges,definition.Bindings,definition.Roots,definition.Ports,definition.Grids)));
        var stored=BookedSideProgram.Read(bytes,new(BookedSideProgram.Digest(bytes),definition.Manifest,definition.Family,definition.EconomicIdentity,definition.PricingBindingIdentity));
        foreach(var fixedCount in new[]{4,5})
        {
            var at=publication.At(month.AddDays(fixedCount-1));var context=new ResolvedCalculationContext(Guid.NewGuid(),"assessment-test",at,at,at,at);
            MarketSnapshot Sample(int n)
            {
                var lookup=lookups[n].Select(at);var sampleAt=lookup.FixingAt<at?lookup.FixingAt:at;
                var observed=n<fixedCount?lookup.FixingAt:at;
                return new MarketSnapshot(Guid.NewGuid(),definitions,sampleAt,sampleAt,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
                    [new(new(lookup.Series,InputUse.Variable),new(new(definitions.CatalogId,Guid.NewGuid()),lookup.Series,lookup.Source,lookup.Role,PublicationState.Final,observed,D((70+2*n).ToString())))]).WithKnowledge(context.ContextId,at);
            }
            var samples=lookups.Select((l,n)=>new ContractObservationSample(l.Select(at),model,Sample(n))).ToImmutableArray();
            var pricing=ContractObservationPricing.Compile(samples,context,new Bindings());var scenario=ConnectedScenario.Base(pricing.Plan);
            if(fixedCount==4) Reject("crude_assessment_unfixed",()=>side.FinalPrice(pricing));
            else
            {
                var final=side.FinalPrice(pricing);
                Equal(final.Price.ExactTimes(new(D("1000"),quote.Quantity)),"76000");
                if(!final.Observations.Select(o=>o.Observation).SequenceEqual(samples.Select(s=>s.Snapshot.Selections.Single().Observation.Key)))
                    throw new Exception("Final assessment evidence must retain each exact source observation in calendar order.");
            }
            SelectedObservation Mark(SeriesKey series,string value)=>new(new(series,InputUse.Variable),new(new(definitions.CatalogId,Guid.NewGuid()),series,R("source"),ObservationRole.TraderMark,PublicationState.Final,at,D(value)));
            var snapshot=new MarketSnapshot(Guid.NewGuid(),definitions,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
                fixedCount==4?[Mark(physicalSeries,"80"),samples[^1].Snapshot.Selections[0]]:[Mark(physicalSeries,"80"),Mark(fSeries,"78")]).WithKnowledge(context.ContextId,at);
            var discount=new ExplicitDiscounting(D("1"),DiscountFactorSource.Undiscounted);
            var view=new SideValuationContext(snapshot,discount).WithContractObservations(pricing,scenario);
            Equal(side.PV(view).PresentValue.Scale(D("-1000")),"-76000");
            if(side.DependenciesAt(snapshot).Length!=(fixedCount==4?1:0))throw new Exception("Only unfixed forecast inputs declare exposure.");
            if(fixedCount==4)
            {
                var point=pricing.Points[lookups[4].Forecast];
                var up=scenario.WithShifts([new(CurveShockCoordinate.MarketQuote,new PointCurveTarget(point.Curve,[point.PointId]),PriceUnit.FromQuote(quote),D("5"),CurveShift.ParentAdditive)]);
                Equal(side.PV(view.WithContractObservations(pricing,up)).PresentValue.Scale(D("-1000")),"-77000");
            }
            Equal(side.PV(view).PresentValue.Scale(D("-1000")),"-76000");
            var bad=samples[0] with{Snapshot=samples[0].Snapshot with{Selections=[]}};
            Reject("missing_observation",()=>ContractObservationPricing.Compile(samples.SetItem(0,bad),context,new Bindings()));
            // Keep the same forecast factor in the shared scenario after fixing;
            // the fixed consideration must then ignore its up/down shocks.
            var dependencies=purchase.Sides.SelectMany(s=>s.Side.DependenciesAt(snapshot)).Append(new CurveRequest(fCurve.Key,forecast.Key)).Distinct().ToImmutableArray();
            var export=model.Compile(snapshot,dependencies,false,context);
            var merged=ConnectedCurves.MergeDefinitions(export.Definitions.Concat(pricing.Definitions));
            var bindings=dependencies.ToImmutableDictionary(r=>r,r=>export.Points[(r,InputUse.Variable)]);
            var plan=ConnectedCurves.Compile(merged,[..bindings.Values.Concat(pricing.Points.Values).Distinct()],context,new Bindings());
            var connected=ConnectedValuation.Prepare(ConnectedScenario.Base(plan),snapshot,[..samples.Select(s=>s.Snapshot)]).WithContractObservations(pricing);
            var authority=model.Build(snapshot,dependencies);var market=connected.ProgramMarket(bindings,authority);
            var physicalContext=SideValuationContext.ForPhysicalCrude(market,market,discount,[assignment],lookups);
            Equal(purchase.PV(physicalContext).PresentValue.Scale(D("1000")),"4000");
            inspect?.Invoke(purchase,physicalContext);
            var programs=purchase.Sides.Select(s=>new RetainedCrudeMember(s.Side.Id,s.Coefficient,BookedSideProgram.Compile(ScheduleDefinitionCompiler.Generate(s.Side)))).ToImmutableArray();
            var retained=new RetainedCrudeInstrument(Guid.NewGuid(),assignment,programs,lookups);
            inspect?.Invoke(retained,physicalContext.WithUnitEvaluation(snapshot.ValuationAt,false,ValuationMeasure.PresentValue,default)
                .WithRetainedPrograms(new(ScheduleMarketSources.ForPhysicalCrude(market,[assignment],lookups),market)));
            var trade=new Trade(Guid.NewGuid(),Guid.NewGuid(),[new(Guid.NewGuid(),retained,new(D("1000"),quote.Quantity))]);
            var portfolio=ValuationPortfolio.FromTrades([trade],new(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,discount));
            var prepared=RiskEngine.PrepareConnected(connected,bindings,[portfolio],authority);
            var bump=new ConnectedRiskBump(CurveShockCoordinate.MarketQuote,new ContractCurveTarget(fCurve.Key,forecast.Key),PriceUnit.FromQuote(quote),D("5"),ConnectedRiskBump.Convention);
            var risk=RiskEngine.CalculateExact(prepared,[bump],RiskEngine.ExactNumericalPolicy,default,RiskDetail.Holdings);
            Equal(risk.Groups.Single().BasePositions.Single().Value,"4000");
            var values=risk.Groups.Single().Factors.Single().Totals.Single().Values;
            Equal(values.Up,fixedCount==4?"3000":"4000");Equal(values.Down,fixedCount==4?"5000":"4000");
            Equal(ScheduleMarketSources.ForPhysicalCrude(market,[assignment],lookups).Evaluate(stored,side.Id,market,discount).PresentValue.Scale(D("-1000")),"-76000");
        }
        Console.WriteLine("PASS crude assessment: exact monthly calendar, independent actual/forecast sources, rational mean and forecast-only scenario exposure");
    }
    sealed class Bindings:ICurveBindingResolver
    {
        public CurveKey Resolve(LogicalCurveKey key,ResolvedCalculationContext context)=>throw new Exception("Unexpected external binding.");
        public void RequireVisible(CurveKey curve,ResolvedCalculationContext context){}
    }
}
