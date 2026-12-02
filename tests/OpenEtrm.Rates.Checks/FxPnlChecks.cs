using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

internal static class FxPnlChecks
{
    internal static int Run()
    {
        var references=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string code)=>new(references,code);
        var at=DateTimeOffset.Parse("2026-11-20T16:00:00Z");var end=at.AddDays(3);var oldKnowledge=end.AddDays(1);var later=oldKnowledge.AddDays(1);
        var owner=new AccountingPositionKey(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var flowId=Guid.NewGuid();
        ExactMoney Money(string text,ReferenceKey currency)=>ExactMoney.Parse(text,currency);
        FxPnlPoint Point(DateTimeOffset time,DateTimeOffset known,ReferenceKey currency,string value,ImmutableArray<AccountingFlow> cash)=>
            new(new(Guid.NewGuid(),Guid.NewGuid(),time,known,[new(owner,Money(value,currency))],cash,PnlAccountingCoverage.Complete),
                ImmutableDictionary<AccountingPositionKey,FxPnlValueBasis>.Empty.Add(owner,FxPnlValueBasis.CurrentPresentValue));
        // These rates are obtained from real same-anchor zero-rate bundles, not
        // translated native cash revisions or fabricated allocation identities.
        FxReportingRate Rate(ReferenceKey currency,DateTimeOffset time,DateTimeOffset known,string mid)=>FxPnlFixture.Rate(currency,R("usd"),time,known,mid);
        foreach(var currency in new[]{R("eur"),R("gbp"),R("cad")})
        {
            var opening=Point(at,oldKnowledge,currency,"100",[]);var closing=Point(end,later,currency,"105",[]);
            var rates=new FxReportingMarket(R("usd"),FxReportingNumerics.Policy,
                [new(new(currency,at,oldKnowledge,FxPnlRateUse.Endpoint),Rate(currency,at,oldKnowledge,"1.1")),
                 new(new(currency,end,later,FxPnlRateUse.Endpoint),Rate(currency,end,later,"1.2"))]);
            var joint=FxReportingPnl.Compare(opening,closing,rates);
            Equal(joint.Total!.EconomicPnl,"16");Equal(joint.Native.Positions.Single().EconomicPnl,"5");
            var paid=new AccountingFlow(flowId,1,owner,end,later,Money("100",currency),AccountingFlowKind.EconomicCash);
            var paidRates=new FxReportingMarket(R("usd"),FxReportingNumerics.Policy,
                [new(new(currency,at,oldKnowledge,FxPnlRateUse.Endpoint),Rate(currency,at,oldKnowledge,"1.1")),
                 new(new(currency,end,later,FxPnlRateUse.Endpoint),Rate(currency,end,later,"1.1")),
                 new(new(currency,end,later,FxPnlRateUse.Cash),Rate(currency,end,later,"1.1"))]);
            var settled=FxReportingPnl.Compare(opening,Point(end,later,currency,"0",[paid]),paidRates);
            Equal(settled.Total!.EconomicPnl,"0");Equal(settled.Total.PeriodCash,"110");
            // FX correction changes no native allocation revision or amount.
            var historical=paid with{EffectiveAt=at.AddHours(-1),KnownAt=oldKnowledge.AddHours(-1)};
            var corrections=new FxReportingMarket(R("usd"),FxReportingNumerics.Policy,
                [new(new(currency,at,oldKnowledge,FxPnlRateUse.Endpoint),Rate(currency,at,oldKnowledge,"1.1")),
                 new(new(currency,end,later,FxPnlRateUse.Endpoint),Rate(currency,end,later,"1.1")),
                 new(new(currency,historical.EffectiveAt,oldKnowledge,FxPnlRateUse.Cash),Rate(currency,historical.EffectiveAt,oldKnowledge,"1.1")),
                 new(new(currency,historical.EffectiveAt,later,FxPnlRateUse.Cash),Rate(currency,historical.EffectiveAt,later,"1.12"))]);
            var corrected=FxReportingPnl.Compare(Point(at,oldKnowledge,currency,"0",[historical]),Point(end,later,currency,"0",[historical]),corrections);
            Equal(corrected.Native.Positions.Single().PriorCashKnowledgeAdjustment,"0");Equal(corrected.Total!.PriorCashKnowledgeAdjustment,"2");
            var revised=historical with{Revision=2,KnownAt=later,Amount=Money("110",currency)};
            var both=FxReportingPnl.Compare(Point(at,oldKnowledge,currency,"0",[historical]),Point(end,later,currency,"0",[revised]),corrections);
            Equal(both.Native.Positions.Single().PriorCashKnowledgeAdjustment,"10");Equal(both.Total!.PriorCashKnowledgeAdjustment,"13.2");
            var restatedRates=new FxReportingMarket(R("usd"),FxReportingNumerics.Policy,
                [new(new(currency,at,later,FxPnlRateUse.Endpoint),Rate(currency,at,later,"1.1")),
                 new(new(currency,end,later,FxPnlRateUse.Endpoint),Rate(currency,end,later,"1.1")),
                 new(new(currency,historical.EffectiveAt,later,FxPnlRateUse.Cash),Rate(currency,historical.EffectiveAt,later,"1.12"))]);
            Equal(FxReportingPnl.Compare(Point(at,later,currency,"0",[revised]),Point(end,later,currency,"0",[revised]),restatedRates).Total!.PriorCashKnowledgeAdjustment,"0");
            var missing=FxReportingPnl.Compare(opening,closing,new(R("usd"),FxReportingNumerics.Policy,[]));
            if(missing.Total is not null||missing.Positions.Single().ErrorCode!="fx_rate_missing")throw new Exception("Missing FX produced a complete reporting total.");
            Equal(missing.Native.Positions.Single().EconomicPnl,"5");
            var untyped=FxReportingPnl.Compare(opening with{ValueBases=ImmutableDictionary<AccountingPositionKey,FxPnlValueBasis>.Empty},closing,rates);
            if(untyped.Total is not null||untyped.Positions.Single().ErrorCode!="fx_value_basis")throw new Exception("An undeclared native value basis was converted.");
            var fee=new AccountingFlow(Guid.NewGuid(),1,owner,end,later,Money("-3",currency),AccountingFlowKind.Commission);
            var missingFee=FxReportingPnl.Compare(opening,closing with{Accounting=closing.Accounting with{Flows=[fee]}},rates);
            if(missingFee.Total is null)throw new Exception("Missing commission FX hid complete gross reporting P&L.");
            Equal(missingFee.Total.EconomicPnl,"16");
            if(missingFee.Commissions.Amount is not null||missingFee.Positions.Single().Commissions.ErrorCode!="fx_rate_missing")
                throw new Exception("Missing commission FX was reported as a complete fee amount.");
        }
        Console.WriteLine("PASS FX P&L across EUR, GBP and CAD: native values preserved, joint movement, paid lifecycle conservation, independent FX cash corrections and incomplete translation refusal.");
        return 1;
    }
    private static void Equal(ExactMoney value,string expected)
    {if(value.ToExactString()!=expected)throw new Exception($"Expected {expected}, got {value.ToExactString()}.");}
}

internal static class FxPnlFixture
{
    internal static FxReportingRate Rate(ReferenceKey from,ReferenceKey to,DateTimeOffset at,DateTimeOffset known,string mid)
        =>FxReportingRate.FromQuote(Curve(from,to,at,known,mid).At(at),false,known);
    internal static FxForwardCurve Curve(ReferenceKey from,ReferenceKey to,DateTimeOffset at,DateTimeOffset known,string mid,
        string baseRate="0",string quoteRate="0",int lag=1)
    {
        var revision=new DefinitionRevision(from.Revision.CatalogId,Guid.NewGuid());var sourceKey=new ReferenceKey(from.Revision,"synthetic_fx");
        var series=Enumerable.Range(0,3).Select(_=>new SeriesKey(revision,Guid.NewGuid())).ToArray();
        var observations=series.Select((s,i)=>new MarketObservation(new(revision.CatalogId,Guid.NewGuid()),s,sourceKey,
            i==0?ObservationRole.IndexFixing:ObservationRole.Parameter,PublicationState.Final,at,ExactDecimal.Parse(i==0?mid:i==1?baseRate:quoteRate))).ToArray();
        var snapshot=new MarketSnapshot(Guid.NewGuid(),revision,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [..observations.Select(o=>new SelectedObservation(new(o.Series,o.Role==ObservationRole.IndexFixing?InputUse.FrozenFact:InputUse.Variable),o))]).WithKnowledge(Guid.NewGuid(),known);
        var day=DateOnly.FromDateTime(at.UtcDateTime);
        var calendar=new CalendarDefinition(new(from.Revision,"synthetic_all_days"),day.AddDays(-1),day.AddDays(366),0,[],CalendarDefinition.Implementation);
        var pair=new FxPairDefinition(new(revision,"synthetic_pair"),from,to,series[0],sourceKey,FxMath.ZeroBasis);
        var clock=OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc);
        var fixing=new FxSpotFixing(Guid.NewGuid(),1,pair,snapshot,observations[0].Key,day,at.AddDays(lag),at,at,new(lag,calendar,calendar,FxSpotSettlement.Policy),
            new(clock,clock,TimeOnly.FromDateTime(at.UtcDateTime),FxSpotDateRule.Policy));
        CurrencyDiscountCurve Curve(ReferenceKey currency,int n)=>new(Guid.NewGuid(),currency,new(new(revision,"rates_"+n),currency,sourceKey,
            RateConventionSet.Parse("actual_365_fixed","simple","linear_zero","none","decimal_per_year"),[new("1Y",series[n],day.AddDays(365))],Guid.NewGuid(),1));
        return new(new(fixing,Curve(from,1),snapshot,Curve(to,2),snapshot,FxForwardCurve.BundlePolicy,RateDiscountTiming.Version));
    }
}
