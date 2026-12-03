using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class RatesCurveTests
{
    private static readonly DateTimeOffset At = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Date = new(2030, 1, 1);

    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision refs = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly SeriesKey a;
    private readonly SeriesKey b;
    private readonly RateCurveDefinition definition;
    private readonly MarketSnapshot snapshot;

    public RatesCurveTests()
    {
        a = new SeriesKey(revision, Guid.NewGuid()); b = new SeriesKey(revision, Guid.NewGuid());
        definition = new RateCurveDefinition(new(revision, "rates"), R("ccy"), R("source"), RateConventionSet.Parse("actual_365_fixed", "simple", "log_linear_discount", "none", "decimal_per_year"), [new("10D", a, Date.AddDays(10)), new("20D", b, Date.AddDays(20))], Guid.NewGuid(), 1);
        snapshot = new MarketSnapshot(Guid.NewGuid(), revision, At, At, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [new(new(a, InputUse.Variable), Observation(a, "0")), new(new(b, InputUse.Variable), Observation(b, "0.73"))]);
    }

    private ReferenceKey R(string code) => new(refs, code);
    private MarketObservation Observation(SeriesKey series, string rate) => new(new(revision.CatalogId, Guid.NewGuid()), series, R("source"), ObservationRole.Parameter, PublicationState.Final, At, ExactDecimal.Parse(rate));

    [Fact(DisplayName = "rates curve: shared typed evaluator, exact factors, log-discount brackets, the t_0 anchor and coverage rejection")]
    public void SharedEvaluatorGivesExactFactorsAndBrackets()
    {
        var curve = new RatesCurve(definition, snapshot);
        var selected = curve.Lookup(Date.AddDays(15));
        Assert.False(selected.Policy is not RatesCurvePolicy { Conventions: { DayCount: "actual_365_fixed", Compounding: "simple" } } || selected.Inputs.Length != 2,
            "A discount lookup must retain its selected interpolation/construction policies and exact two-pillar evidence.");
        var values = curve.LookupMany([Date.AddDays(10), Date.AddDays(15), Date.AddDays(15), Date.AddDays(20)]).Select(result => result.Value).ToImmutableArray();
        Assert.Equal("1", values[0].Value.ToString());
        Assert.Equal("0.980580675690920159", values[1].Value.ToString());
        Assert.Equal("0.961538461538461538", values[3].Value.ToString());
        Assert.Same(values[1], values[2]);
        Assert.Equal(2, values[1].Pillars.Length);
        Assert.Equal(snapshot.Id, values[1].SnapshotId);
        // t_0 discounts at exactly 1 from no inputs; before the first pillar t_0 is the left bracket (D359); nothing extrapolates.
        var today = curve.Lookup(Date);
        Assert.Empty(today.Inputs);
        Assert.Equal("1", today.Value.Value.ToString());
        Assert.Single(curve.Lookup(Date.AddDays(9)).Inputs);
        Rejects.Code("discount_coverage", () => curve.Lookup(Date.AddDays(21)));
    }

    [Fact(DisplayName = "rates curve: exact rational discount-ratio rounding matches independent oracles")]
    public void DiscountRatioRoundingMatchesIndependentOracles()
    {
        Assert.Equal("0.000000007450580597", RateCurveMath.DiscountRatio(ExactDecimal.Parse("1"), ExactDecimal.Parse("134217728"), RateCurveMath.DiscountRatioPolicy).ToString());
        Assert.Equal("0.000001907348632812", RateCurveMath.DiscountRatio(ExactDecimal.Parse("1"), ExactDecimal.Parse("524288"), RateCurveMath.DiscountRatioPolicy).ToString());
    }

    [Fact(DisplayName = "rates curve: conditional frozen-curve roll retains both numerator and denominator sources")]
    public void FrozenCurveRollRetainsBothSources()
    {
        var key = new SidePaymentKey(Guid.NewGuid(), 0, At.AddDays(20), R("ccy"));
        var discounting = new CurrencyDefaultDiscounting([key], snapshot, true, new(Guid.NewGuid(), R("ccy"), definition));
        var rolled = Assert.Single(discounting.ResolveForValuation([key], snapshot, At.AddDays(15), ClockChange.FrozenInputs));
        var difference = rolled.DiscountFactor - ExactDecimal.Parse("0.980580675690920159");
        Assert.False(difference.CompareTo(ExactDecimal.Parse("0.000000000000000002")) > 0 || difference.CompareTo(ExactDecimal.Parse("-0.000000000000000002")) < 0 ||
            !ReferenceEquals(rolled.Snapshot, snapshot) || rolled.ClockRoll is not { AnchorObservations.Length: 2 },
            "Frozen dated discount roll did not rebase the full retained curve with source evidence.");
        Rejects.Code("valuation_time_event", () => discounting.ResolveForValuation([key], snapshot, At.AddDays(21), ClockChange.FrozenInputs));
    }

    // D359: a payment discounts from a definition's own conventions; the factor is an independent 50-digit oracle.
    [Fact(DisplayName = "rates curve: a payment discounts from its definition's own conventions and currency")]
    public void PaymentDiscountsFromItsDefinitionsOwnConventionsAndCurrency()
    {
        var continuous = RateConventionSet.Parse("actual_365_fixed", "continuous", "log_linear_discount", "flat_forward", "percent_per_year");
        var rolling = new RateCurveDefinition(new(revision, "usd_rolling"), R("usd"), R("source"), continuous, [new("1Y", a, Date.AddDays(365)), new("2Y", b, Date.AddDays(730))], Guid.NewGuid(), 1);
        var marks = snapshot with { Selections = [new(new(a, InputUse.Variable), Observation(a, "4.30")), new(new(b, InputUse.Variable), Observation(b, "4.10"))] };
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("usd"), rolling);
        var payment = PaymentDiscount.Resolve(true, R("usd"), Date.AddDays(500), marks, mapping);
        Assert.Equal("0.944193025537330858", payment.Factor.ToString());
        Assert.Equal(continuous, payment.Conventions);
        Assert.Equal(2, payment.Pillars.Length);
        var extrapolated = PaymentDiscount.Resolve(true, R("usd"), Date.AddDays(900), marks, mapping).Factor - ExactDecimal.Parse("0.904688689863042511");
        Assert.False(extrapolated.CompareTo(ExactDecimal.Parse("0.000000000000000001")) > 0 || extrapolated.CompareTo(ExactDecimal.Parse("-0.000000000000000001")) < 0,
            "Flat-forward extrapolation after the last pillar is not within one unit of the 18th place of the oracle.");
        Rejects.Code("discount_curve", () => PaymentDiscount.Resolve(true, R("usd"), Date.AddDays(500), marks, mapping with { Definition = rolling with { Currency = R("eur") } }));
    }
}
