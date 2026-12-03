using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Rates.Tests;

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
