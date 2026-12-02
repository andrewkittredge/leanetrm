using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

internal static class FxForwardCurveChecks
{
    internal static int Run()
    {
        var catalog=Guid.NewGuid();var revision=new DefinitionRevision(catalog,Guid.NewGuid());var refs=new ReferenceRevision(catalog,Guid.NewGuid());
        ReferenceKey R(string code)=>new(refs,code);
        var anchor=new DateTimeOffset(2031,1,1,0,0,0,TimeSpan.Zero);var cutoff=anchor.AddDays(2);
        var usdSeries=new SeriesKey(revision,Guid.NewGuid());var cadSeries=new SeriesKey(revision,Guid.NewGuid());var spotSeries=new SeriesKey(revision,Guid.NewGuid());
        MarketObservation Observation(SeriesKey series,string value,ObservationRole role)=>new(new(catalog,Guid.NewGuid()),series,R("synthetic_source"),role,PublicationState.Final,anchor,ExactDecimal.Parse(value));
        var spot=Observation(spotSeries,"1.1",ObservationRole.IndexFixing);
        var source=new MarketSnapshot(Guid.NewGuid(),revision,anchor,anchor,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [..new[]{Observation(usdSeries,"0.25",ObservationRole.Parameter),Observation(cadSeries,"0.5625",ObservationRole.Parameter),spot}
                .Select(o=>new SelectedObservation(new(o.Series,o.Role==ObservationRole.IndexFixing?InputUse.FrozenFact:InputUse.Variable),o))]).WithKnowledge(Guid.NewGuid(),cutoff);
        CurrencyDiscountCurve Curve(string code,SeriesKey series)=>new(Guid.NewGuid(),R(code),new(new(revision,code+"_rates"),R(code),R("synthetic_source"),
            RateConventionSet.Parse("actual_365_fixed","simple","linear_zero","none","decimal_per_year"),
            [new("1Y",series,new(2032,1,1))],Guid.NewGuid(),1));
        CalendarDefinition Calendar(string code)=>new(R(code),new(2031,1,1),new(2032,1,2),96,[],CalendarDefinition.Implementation);
        var settlement=new FxSpotSettlement(1,Calendar("cad_days"),Calendar("usd_days"),FxSpotSettlement.Policy);
        var pair=new FxPairDefinition(new(revision,"usd_cad"),R("usd"),R("cad"),spotSeries,R("synthetic_source"),FxMath.ZeroBasis);
        var clock=OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc);
        var fixing=new FxSpotFixing(Guid.NewGuid(),1,pair,source,spot.Key,new(2031,1,1),anchor.AddDays(1),anchor.AddMinutes(5),anchor.AddMinutes(6),settlement,
            new(clock,clock,new(0,0),FxSpotDateRule.Policy));
        var usd=Curve("usd",usdSeries);var cad=Curve("cad",cadSeries);
        FxMarketBundle Bundle(FxSpotFixing selected,MarketSnapshot baseSource,MarketSnapshot quoteSource)=>
            new(selected,usd,baseSource,cad,quoteSource,FxForwardCurve.BundlePolicy,RateDiscountTiming.Version);
        FxForwardCurve Build(FxSpotFixing selected,MarketSnapshot baseSource,MarketSnapshot quoteSource)=>
            new(Bundle(selected,baseSource,quoteSource));
        var curve=Build(fixing,source,source);var future=curve.At(anchor.AddDays(365));var immediate=curve.At(anchor);
        // At the spot value date, parity must reproduce the retained outright spot exactly.
        if(curve.At(fixing.SpotAt).Factor!=new OpenEtrm.Shared.Numerics.SignedRatio(11,10))throw new Exception("Spot-date forward did not recover its retained fixing.");
        var nativePv=ExactMoney.Parse("80",R("usd"));
        var direct=FxReportingNumerics.Translate(nativePv,R("cad"),immediate.Factor,FxReportingNumerics.Policy);
        var viaFuture=FxReportingNumerics.Translate(ExactMoney.Parse("64",R("usd")),R("cad"),future.Factor,FxReportingNumerics.Policy);
        if(direct!=viaFuture||future.BaseMaturity.Factor.ToString()!="0.8"||future.QuoteMaturity.Factor.ToString()!="0.64")
            throw new Exception("Native PV and forward-converted discounted cash failed the same-bundle parity identity.");
        if(future.BaseMaturity.Definition?.CurveTerms?.DefinitionId!=usd.Definition.DefinitionId||future.QuoteMaturity.Definition?.CurveTerms?.DefinitionId!=cad.Definition.DefinitionId)
            throw new Exception("FX forward lost the exact currency curve definitions.");
        Reject("fx_bundle",()=>Build(fixing,source with{ValuationAt=anchor.AddHours(1)},source));
        Reject("fx_bundle",()=>Build(fixing,source,source.WithKnowledge(Guid.NewGuid(),cutoff.AddDays(1))));
        Reject("fx_fixing",()=>Build(fixing with{KnownAt=cutoff.AddDays(1)},source,source));
        Reject("fx_settlement",()=>Build(fixing with{SpotAt=anchor.AddDays(2)},source,source));
        Reject("fx_settlement",()=>Build(fixing with{SpotAt=anchor.AddDays(1).AddHours(1)},source,source));
        Reject("fx_settlement",()=>Build(fixing with{TradeDate=new(2031,1,2),SpotAt=anchor.AddDays(2)},source,source));
        Reject("fx_date",()=>curve.At(anchor.AddTicks(-10)));
        Reject("discount_coverage",()=>curve.At(anchor.AddDays(366)));
        var profile=new FxFixingSchedule(R("synthetic_midnight"),Calendar("publication"),OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc),
            new(0,0),new(0,5),FxFixingSchedule.FinalMid,FxFixingSchedule.FrozenCarry);
        var originalSource=source.WithKnowledge(Guid.NewGuid(),anchor.AddHours(11));
        var original=Bundle(fixing with{Snapshot=originalSource},originalSource,originalSource);
        // A curve-only correction is a new complete bundle revision, even when
        // the spot observation itself is unchanged.
        var revisedSource=source with{Id=Guid.NewGuid(),Selections=[..source.Selections.Select(s=>s.Input.Series==cadSeries?
            s with{Observation=s.Observation with{Key=new(catalog,Guid.NewGuid()),Value=ExactDecimal.Parse("0.25")}}:s)]};
        var corrected=Bundle(fixing with{Revision=2,KnownAt=anchor.AddDays(1),Snapshot=revisedSource},revisedSource,revisedSource);
        var payment=anchor.AddHours(10);
        if(FxFixingSelection.Select(pair,profile,[corrected,original],payment,anchor.AddHours(11))!=original||
            FxFixingSelection.Select(pair,profile,[original,corrected],payment,cutoff)!=corrected)
            throw new Exception("Cash fixing revisions must resolve independently under original and restated knowledge.");
        if(new FxForwardCurve(original).At(anchor).Factor==new FxForwardCurve(corrected).At(anchor).Factor)
            throw new Exception("A retained curve-only correction did not change the conversion factor.");
        Reject("fx_fixing_missing",()=>FxFixingSelection.Select(pair,profile,[],payment,cutoff));
        Reject("fx_fixing_missing",()=>FxFixingSelection.Select(pair,profile,[original],anchor.AddDays(1).AddHours(10),cutoff));
        Reject("fx_fixing_revision",()=>FxFixingSelection.Select(pair,profile,[original,corrected with{Fixing=corrected.Fixing with{KnownAt=fixing.KnownAt}}],payment,cutoff));
        Reject("fx_bundle_knowledge",()=>FxFixingSelection.Select(pair,profile,[Bundle(fixing,source,source)],payment,anchor.AddHours(11)));
        var carried=FxReportingRate.FromQuote(new FxForwardCurve(original).At(payment),false,cutoff);
        if(carried.KnownAt!=cutoff||carried.Legs[0].Quote.Bundle!=original)
            throw new Exception("Report selection cutoff replaced the older retained bundle context.");
        Reject("fx_bundle_knowledge",()=>FxReportingRate.FromQuote(curve.At(anchor),false,anchor.AddHours(11)));
        Console.WriteLine("PASS FX curve: same-anchor currency curves, spot-date normalization, exact parity and retained curve/fixing evidence.");
        return 1;
    }
    private static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Expected "+code);}
}
