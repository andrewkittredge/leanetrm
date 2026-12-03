using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class FxForwardCurveTests
{
    private static readonly DateTimeOffset Anchor = new(2031, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = Anchor.AddDays(2);
    private static readonly DateTimeOffset Payment = Anchor.AddHours(10);

    private readonly Guid catalog = Guid.NewGuid();
    private readonly ReferenceRevision refs;
    private readonly SeriesKey cadSeries;
    private readonly MarketSnapshot source;
    private readonly FxPairDefinition pair;
    private readonly FxSpotFixing fixing;
    private readonly CurrencyDiscountCurve usd;
    private readonly CurrencyDiscountCurve cad;
    private readonly FxForwardCurve curve;
    private readonly FxFixingSchedule profile;
    private readonly FxMarketBundle original;
    private readonly FxMarketBundle corrected;

    public FxForwardCurveTests()
    {
        var revision = new DefinitionRevision(catalog, Guid.NewGuid()); refs = new ReferenceRevision(catalog, Guid.NewGuid());
        var usdSeries = new SeriesKey(revision, Guid.NewGuid()); cadSeries = new SeriesKey(revision, Guid.NewGuid()); var spotSeries = new SeriesKey(revision, Guid.NewGuid());
        MarketObservation Observation(SeriesKey series, string value, ObservationRole role) => new(new(catalog, Guid.NewGuid()), series, R("synthetic_source"), role, PublicationState.Final, Anchor, ExactDecimal.Parse(value));
        var spot = Observation(spotSeries, "1.1", ObservationRole.IndexFixing);
        source = new MarketSnapshot(Guid.NewGuid(), revision, Anchor, Anchor, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [..new[]{Observation(usdSeries,"0.25",ObservationRole.Parameter),Observation(cadSeries,"0.5625",ObservationRole.Parameter),spot}
                .Select(o=>new SelectedObservation(new(o.Series,o.Role==ObservationRole.IndexFixing?InputUse.FrozenFact:InputUse.Variable),o))]).WithKnowledge(Guid.NewGuid(), Cutoff);
        CurrencyDiscountCurve Curve(string code, SeriesKey series) => new(Guid.NewGuid(), R(code), new(new(revision, code + "_rates"), R(code), R("synthetic_source"),
            RateConventionSet.Parse("actual_365_fixed", "simple", "linear_zero", "none", "decimal_per_year"),
            [new("1Y", series, new(2032, 1, 1))], Guid.NewGuid(), 1));
        var settlement = new FxSpotSettlement(1, Calendar("cad_days"), Calendar("usd_days"), FxSpotSettlement.Policy);
        pair = new FxPairDefinition(new(revision, "usd_cad"), R("usd"), R("cad"), spotSeries, R("synthetic_source"), FxMath.ZeroBasis);
        var clock = OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc);
        fixing = new FxSpotFixing(Guid.NewGuid(), 1, pair, source, spot.Key, new(2031, 1, 1), Anchor.AddDays(1), Anchor.AddMinutes(5), Anchor.AddMinutes(6), settlement,
            new(clock, clock, new(0, 0), FxSpotDateRule.Policy));
        usd = Curve("usd", usdSeries); cad = Curve("cad", cadSeries);
        curve = Build(fixing, source, source);
        profile = new FxFixingSchedule(R("synthetic_midnight"), Calendar("publication"), OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc),
            new(0, 0), new(0, 5), FxFixingSchedule.FinalMid, FxFixingSchedule.FrozenCarry);
        var originalSource = source.WithKnowledge(Guid.NewGuid(), Anchor.AddHours(11));
        original = Bundle(fixing with { Snapshot = originalSource }, originalSource, originalSource);
        // A curve-only correction is a new complete bundle revision, even when
        // the spot observation itself is unchanged.
        var revisedSource = source with{Id=Guid.NewGuid(),Selections=[..source.Selections.Select(s=>s.Input.Series==cadSeries?
            s with{Observation=s.Observation with{Key=new(catalog,Guid.NewGuid()),Value=ExactDecimal.Parse("0.25")}}:s)]};
        corrected = Bundle(fixing with { Revision = 2, KnownAt = Anchor.AddDays(1), Snapshot = revisedSource }, revisedSource, revisedSource);
    }

    private ReferenceKey R(string code) => new(refs, code);
    private CalendarDefinition Calendar(string code) => new(R(code), new(2031, 1, 1), new(2032, 1, 2), 96, [], CalendarDefinition.Implementation);
    private FxMarketBundle Bundle(FxSpotFixing selected, MarketSnapshot baseSource, MarketSnapshot quoteSource) =>
        new(selected, usd, baseSource, cad, quoteSource, FxForwardCurve.BundlePolicy, RateDiscountTiming.Version);
    private FxForwardCurve Build(FxSpotFixing selected, MarketSnapshot baseSource, MarketSnapshot quoteSource) =>
        new(Bundle(selected, baseSource, quoteSource));

    [Fact(DisplayName = "FX curve: spot-date normalization and exact parity under same-anchor currency curves")]
    public void SpotDateNormalizationAndExactParity()
    {
        var future = curve.At(Anchor.AddDays(365)); var immediate = curve.At(Anchor);
        // At the spot value date, parity must reproduce the retained outright spot exactly.
        Assert.True(curve.At(fixing.SpotAt).Factor == new OpenEtrm.Shared.Numerics.SignedRatio(11, 10), "Spot-date forward did not recover its retained fixing.");
        var nativePv = ExactMoney.Parse("80", R("usd"));
        var direct = FxReportingNumerics.Translate(nativePv, R("cad"), immediate.Factor, FxReportingNumerics.Policy);
        var viaFuture = FxReportingNumerics.Translate(ExactMoney.Parse("64", R("usd")), R("cad"), future.Factor, FxReportingNumerics.Policy);
        Assert.False(direct != viaFuture || future.BaseMaturity.Factor.ToString() != "0.8" || future.QuoteMaturity.Factor.ToString() != "0.64",
            "Native PV and forward-converted discounted cash failed the same-bundle parity identity.");
        Assert.False(future.BaseMaturity.Definition?.CurveTerms?.DefinitionId != usd.Definition.DefinitionId || future.QuoteMaturity.Definition?.CurveTerms?.DefinitionId != cad.Definition.DefinitionId,
            "FX forward lost the exact currency curve definitions.");
    }

    [Fact(DisplayName = "FX curve: inconsistent bundles, fixings, settlement dates and uncovered dates are refused")]
    public void InconsistentBundlesAndUncoveredDatesAreRefused()
    {
        Rejects.Code("fx_bundle", () => Build(fixing, source with { ValuationAt = Anchor.AddHours(1) }, source));
        Rejects.Code("fx_bundle", () => Build(fixing, source, source.WithKnowledge(Guid.NewGuid(), Cutoff.AddDays(1))));
        Rejects.Code("fx_fixing", () => Build(fixing with { KnownAt = Cutoff.AddDays(1) }, source, source));
        Rejects.Code("fx_settlement", () => Build(fixing with { SpotAt = Anchor.AddDays(2) }, source, source));
        Rejects.Code("fx_settlement", () => Build(fixing with { SpotAt = Anchor.AddDays(1).AddHours(1) }, source, source));
        Rejects.Code("fx_settlement", () => Build(fixing with { TradeDate = new(2031, 1, 2), SpotAt = Anchor.AddDays(2) }, source, source));
        Rejects.Code("fx_date", () => curve.At(Anchor.AddTicks(-10)));
        Rejects.Code("discount_coverage", () => curve.At(Anchor.AddDays(366)));
    }

    [Fact(DisplayName = "FX curve: cash fixing revisions resolve independently under original and restated knowledge")]
    public void FixingRevisionsResolveByKnowledge()
    {
        Assert.False(FxFixingSelection.Select(pair, profile, [corrected, original], Payment, Anchor.AddHours(11)) != original ||
            FxFixingSelection.Select(pair, profile, [original, corrected], Payment, Cutoff) != corrected,
            "Cash fixing revisions must resolve independently under original and restated knowledge.");
        Assert.False(new FxForwardCurve(original).At(Anchor).Factor == new FxForwardCurve(corrected).At(Anchor).Factor,
            "A retained curve-only correction did not change the conversion factor.");
        Rejects.Code("fx_fixing_missing", () => FxFixingSelection.Select(pair, profile, [], Payment, Cutoff));
        Rejects.Code("fx_fixing_missing", () => FxFixingSelection.Select(pair, profile, [original], Anchor.AddDays(1).AddHours(10), Cutoff));
        Rejects.Code("fx_fixing_revision", () => FxFixingSelection.Select(pair, profile, [original, corrected with { Fixing = corrected.Fixing with { KnownAt = fixing.KnownAt } }], Payment, Cutoff));
        Rejects.Code("fx_bundle_knowledge", () => FxFixingSelection.Select(pair, profile, [Bundle(fixing, source, source)], Payment, Anchor.AddHours(11)));
    }

    [Fact(DisplayName = "FX curve: a report selection cutoff retains the older curve and fixing evidence")]
    public void ReportCutoffRetainsTheOlderBundle()
    {
        var carried = FxReportingRate.FromQuote(new FxForwardCurve(original).At(Payment), false, Cutoff);
        Assert.False(carried.KnownAt != Cutoff || carried.Legs[0].Quote.Bundle != original,
            "Report selection cutoff replaced the older retained bundle context.");
        Rejects.Code("fx_bundle_knowledge", () => FxReportingRate.FromQuote(curve.At(Anchor), false, Anchor.AddHours(11)));
    }
}
