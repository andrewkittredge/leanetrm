using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Rates;

public sealed record FxSpotFixing(Guid BundleId,int Revision,FxPairDefinition Pair,MarketSnapshot Snapshot,
    ObservationKey Observation,DateOnly TradeDate,DateTimeOffset SpotAt,DateTimeOffset PublishedAt,DateTimeOffset KnownAt,
    FxSpotSettlement Settlement,FxSpotDateRule Dates);
public sealed record FxMarketBundle(FxSpotFixing Fixing,CurrencyDiscountCurve BaseMapping,MarketSnapshot BaseSource,
    CurrencyDiscountCurve QuoteMapping,MarketSnapshot QuoteSource,string Policy,string TimingPolicy);
public sealed record FxDiscountReceipt(ReferenceKey Currency,Guid SnapshotId,DateTimeOffset Anchor,DateTimeOffset At,
    ExactDecimal Factor,RateDiscountDefinition Definition);
public sealed class FxForwardQuote
{
    public FxMarketBundle Bundle{get;}
    public FxSpotFixing Fixing=>Bundle.Fixing;
    public DateTimeOffset At{get;}
    public SignedRatio Factor{get;}
    public FxDiscountReceipt BaseSpot{get;}
    public FxDiscountReceipt QuoteSpot{get;}
    public FxDiscountReceipt BaseMaturity{get;}
    public FxDiscountReceipt QuoteMaturity{get;}
    internal FxForwardQuote(FxMarketBundle bundle,DateTimeOffset at,SignedRatio factor,FxDiscountReceipt baseSpot,
        FxDiscountReceipt quoteSpot,FxDiscountReceipt baseMaturity,FxDiscountReceipt quoteMaturity)
    {Bundle=bundle;At=at;Factor=factor;BaseSpot=baseSpot;QuoteSpot=quoteSpot;BaseMaturity=baseMaturity;QuoteMaturity=quoteMaturity;}
}

// One complete retained bundle. No wall clock, latest-close search, implicit
// currency mapping or independent fixing/curve refresh participates in valuation.
public sealed class FxForwardCurve
{
    public const string BundlePolicy="fx_same_anchor_bundle_v1";
    public FxMarketBundle Bundle{get;}
    public FxSpotFixing Fixing{get;}
    public MarketObservation Spot{get;}
    public DateTimeOffset Anchor=>Fixing.Snapshot.ValuationAt;
    public DateTimeOffset KnownAt=>Fixing.Snapshot.Knowledge!.KnownAt;
    private readonly CurrencyCurve baseCurve,quoteCurve;
    private readonly FxDiscountReceipt baseSpot,quoteSpot;

    public FxForwardCurve(FxMarketBundle bundle)
    {
        if(bundle is null)throw new MarketDataException("fx_bundle","Select one complete retained FX bundle revision.");
        var (fixing,baseMapping,baseSource,quoteMapping,quoteSource,bundlePolicy,timingPolicy)=bundle;
        if(bundlePolicy!=BundlePolicy||timingPolicy!=RateDiscountTiming.Version||fixing?.Pair is not {} pair||
            fixing.Snapshot is not {} source||source.Knowledge is null||!TradingInstant.IsSupported(source.ValuationAt)||
            source.SelectionPolicy!=InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering||!source.HasCoherentSelections()||
            baseSource is null||quoteSource is null||baseSource.ValuationAt!=source.ValuationAt||quoteSource.ValuationAt!=source.ValuationAt||
            baseSource.Knowledge!=source.Knowledge||quoteSource.Knowledge!=source.Knowledge||
            baseMapping?.Currency!=pair.BaseCurrency||quoteMapping?.Currency!=pair.QuoteCurrency)
            throw new MarketDataException("fx_bundle","Supply spot and both exact currency curves at one anchor and retained knowledge context.");
        Require(pair);
        if(fixing.BundleId==Guid.Empty||fixing.Revision<1||!TradingInstant.IsSupported(fixing.PublishedAt)||
            !TradingInstant.IsSupported(fixing.KnownAt)||fixing.PublishedAt<source.ValuationAt||fixing.KnownAt<fixing.PublishedAt||
            fixing.KnownAt>source.Knowledge.KnownAt||source.Id==Guid.Empty||source.Definitions!=pair.Key.Revision||
            source.MarketCutoff!=source.ValuationAt)
            throw new MarketDataException("fx_fixing","Retain the same-anchor fixing's original publication and eligible revision knowledge time.");
        var selected=source.Selections.SingleOrDefault(s=>s.Input==new InputKey(pair.SpotSeries,InputUse.FrozenFact));
        if(selected?.Observation is not {} spot||spot.Key!=fixing.Observation||spot.Key.Id==Guid.Empty||spot.Key.CatalogId!=pair.Key.Revision.CatalogId||
            spot.Series!=pair.SpotSeries||spot.Source!=pair.Source||spot.Role!=ObservationRole.IndexFixing||spot.State!=PublicationState.Final||
            spot.ObservedAt!=source.ValuationAt||spot.Value.CompareTo(default)<=0)
            throw new MarketDataException("fx_fixing","Select the pair's positive final mid fixing at the exact bundle anchor.");
        if(fixing.Dates is null)throw new MarketDataException("fx_settlement_policy","Retain the source trade-date and exact spot-instant rule.");
        fixing.Dates.Require(source.ValuationAt,fixing.TradeDate,fixing.SpotAt,fixing.Settlement);
        Bundle=bundle;Fixing=fixing;Spot=spot;
        baseCurve=new(baseMapping,baseSource,timingPolicy);quoteCurve=new(quoteMapping,quoteSource,timingPolicy);
        baseSpot=baseCurve.At(fixing.SpotAt);quoteSpot=quoteCurve.At(fixing.SpotAt);
    }
    public FxForwardQuote At(DateTimeOffset maturity)
    {
        if(!TradingInstant.IsSupported(maturity)||maturity<Anchor)
            throw new MarketDataException("fx_date","Query FX at or after its retained bundle anchor; overdue cash uses its current remaining-value policy.");
        var baseMaturity=baseCurve.At(maturity);var quoteMaturity=quoteCurve.At(maturity);
        return new(Bundle,maturity,FxMath.Forward(Spot.Value,baseSpot.Factor,quoteSpot.Factor,
            baseMaturity.Factor,quoteMaturity.Factor,Fixing.Pair.BasisPolicy),baseSpot,quoteSpot,baseMaturity,quoteMaturity);
    }
    private static void Require(FxPairDefinition pair)
    {
        static bool Key(ReferenceKey key)=>key.Revision.CatalogId!=Guid.Empty&&key.Revision.RevisionId!=Guid.Empty&&!string.IsNullOrWhiteSpace(key.Code);
        if(pair.Key.Revision.CatalogId==Guid.Empty||pair.Key.Revision.RevisionId==Guid.Empty||string.IsNullOrWhiteSpace(pair.Key.Code)||
            pair.SpotSeries.Revision!=pair.Key.Revision||pair.SpotSeries.Id==Guid.Empty||!Key(pair.BaseCurrency)||!Key(pair.QuoteCurrency)||!Key(pair.Source)||
            string.Equals(pair.BaseCurrency.Code,pair.QuoteCurrency.Code,StringComparison.OrdinalIgnoreCase)||pair.BasisPolicy!=FxMath.ZeroBasis)
            throw new MarketDataException("fx_pair","Supply an ordered exact currency pair, spot series, source and selected zero-basis policy; reference revisions are never remapped by code.");
    }
    private sealed class CurrencyCurve
    {
        private readonly CurrencyDiscountCurve mapping;
        private readonly MarketSnapshot source;
        private readonly ZeroRateBuild build;
        private readonly ImmutableArray<RatePillarRate> rates;
        private readonly string timingPolicy;
        internal CurrencyCurve(CurrencyDiscountCurve mapping,MarketSnapshot source,string timingPolicy)
        {
            if(mapping.Id==Guid.Empty||mapping.Definition is null||mapping.Definition.Currency!=mapping.Currency||
                mapping.Definition.DefinitionId==Guid.Empty||mapping.Definition.DefinitionVersion<1)
                throw new MarketDataException("fx_bundle","Each currency needs its exact retained mapping and versioned rate definition.");
            this.mapping=mapping;this.source=source;this.timingPolicy=timingPolicy;
            build=new ZeroRateCurve(mapping.Definition).Build(source);
            rates=[..build.Values.Select(v=>new RatePillarRate(v.Maturity,v.DecimalRate))];
        }
        internal FxDiscountReceipt At(DateTimeOffset at)
        {
            var timing=new RateDiscountTiming(source.ValuationAt,at,timingPolicy);
            var result=at==source.ValuationAt?new RateInstantDiscount(ExactDecimal.Parse("1"),[],[]):
                RateCurveMath.InstantDiscount(build.ReferenceDate,rates,timing,build.Conventions);
            var evidence=new RateDiscountDefinition(mapping.Id,mapping.Definition.Key,mapping.Currency,mapping.Definition.Source,
                build.ReferenceDate,DateOnly.FromDateTime(at.UtcDateTime),build.Conventions,build.NumericalPolicy,
                [..result.UsedPillars.Select(i=>new RateDiscountPillar(build.Values[i].Maturity,source.Selections.Single(s=>
                    s.Input==new InputKey(build.Values[i].Series,InputUse.Variable)&&s.Observation.Key==build.Values[i].Observation).Observation))])
                {Timing=timing,CurveTerms=new(mapping.Definition.DefinitionId,mapping.Definition.DefinitionVersion,
                    [..mapping.Definition.Tenors.Select(t=>new RateDiscountTenor(t.Series,t.Maturity))])};
            return new(mapping.Currency,source.Id,source.ValuationAt,at,result.Factor,evidence);
        }
    }
}
