using System.Collections.Immutable;
using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

// Expected factors are independent 50-digit Decimal evaluations rounded once to 18 places, half-even.
public sealed class RateCurveMathTests
{
    private static readonly ExactDecimal Tolerance = ExactDecimal.Parse("0.000000000000000001");
    private static readonly RateConventionSet Continuous = Terms("actual_365_fixed", "continuous");
    private static readonly RateNode OneYear = Node(365, "0.0430", Continuous);
    private static readonly RateNode TwoYear = Node(730, "0.0410", Continuous);

    private static void Near(string expected, ExactDecimal actual)
    {
        var difference = actual - ExactDecimal.Parse(expected);
        Assert.False(difference.CompareTo(Tolerance) > 0 || difference.CompareTo(-Tolerance) < 0, $"Expected {expected}, got {actual}.");
    }
    private static RateConventionSet Terms(string dayCount, string compounding, string interpolation = "log_linear_discount", string extrapolation = "none") =>
        RateConventionSet.Parse(dayCount, compounding, interpolation, extrapolation, "decimal_per_year");
    private static ExactDecimal D(string text) => ExactDecimal.Parse(text);
    private static RateNode Node(int days, string rate, RateConventionSet terms) => new(days, D(rate), RateCurveMath.Factor(D(rate), days, terms));

    [Fact(DisplayName = "day count and compounding factors match the oracle")]
    public void DayCountAndCompoundingFactorsMatchTheOracle()
    {
        Near("0.854615803368122831", RateCurveMath.Factor(D("0.0425"), 1461, Terms("actual_365_fixed", "simple")));
        Near("0.841575821458754610", RateCurveMath.Factor(D("0.0425"), 1461, Terms("actual_360", "continuous")));
        Near("0.846537540280258786", RateCurveMath.Factor(D("0.0425"), 1461, Terms("actual_365_fixed", "annual")));
        Near("0.843566587370921225", RateCurveMath.Factor(D("0.0425"), 1461, Terms("actual_365_fixed", "continuous")));
    }

    [Fact(DisplayName = "interpolation matches the oracle between pillars")]
    public void InterpolationMatchesTheOracleBetweenPillars()
    {
        Near("0.944193025537330858", RateCurveMath.Interpolate(OneYear, TwoYear, 500, Continuous));
        Near("0.943753012601149260", RateCurveMath.Interpolate(OneYear, TwoYear, 500, Terms("actual_365_fixed", "continuous", "linear_zero")));
        Assert.Equal(OneYear.Factor, RateCurveMath.Interpolate(OneYear, TwoYear, 365, Continuous));
        Assert.Equal(TwoYear.Factor, RateCurveMath.Interpolate(OneYear, TwoYear, 730, Continuous));
        Rejects.Code("discount_interpolation", () => RateCurveMath.Interpolate(OneYear, Node(365 + 3661, "0.04", Continuous), 1000, Continuous));
    }

    [Fact(DisplayName = "extrapolation after the last pillar")]
    public void ExtrapolationAfterTheLastPillar()
    {
        Near("0.904688689863042511", RateCurveMath.Extrapolate(OneYear, TwoYear, 900, Terms("actual_365_fixed", "continuous", extrapolation: "flat_forward")));
        Near("0.903846358531547477", RateCurveMath.Extrapolate(OneYear, TwoYear, 900, Terms("actual_365_fixed", "continuous", extrapolation: "flat_zero")));
        Rejects.Code("discount_coverage", () => RateCurveMath.Extrapolate(OneYear, TwoYear, 900, Continuous));
    }

    [Fact(DisplayName = "the t_0 anchor brackets the first pillar")]
    public void AnchorBracketsTheFirstPillar()
    {
        var monday = Node(3, "0.0390", Continuous);
        Near("0.999893156393116265", RateCurveMath.Interpolate(RateNode.Anchor(monday), monday, 1, Continuous));
        Assert.Equal(D("1"), RateCurveMath.Interpolate(RateNode.Anchor(monday), monday, 0, Continuous));
    }

    [Fact(DisplayName = "linear-zero holds the first pillar's zero rate flat from t_0")]
    public void LinearZeroHoldsTheFirstPillarRateFlat()
    {
        var reference = new DateOnly(2030, 1, 1);
        var terms = Terms("actual_365_fixed", "continuous", "linear_zero");
        Near("0.998275461331375783", RateCurveMath.Discount(reference, [new(reference.AddDays(30), D("0.042"))], reference.AddDays(15), terms).Factor);
    }

    [Fact(DisplayName = "a payment uses only the pillars its bracket needs, and those alone reproduce it")]
    public void PaymentUsesOnlyThePillarsItsBracketNeeds()
    {
        var reference = new DateOnly(2030, 1, 1);
        ImmutableArray<RatePillarRate> pillars = [new(reference.AddDays(365), D("0.0430")), new(reference.AddDays(730), D("0.0410"))];
        void Expect(int days, RateConventionSet terms, string? factor, int[] used)
        {
            var result = RateCurveMath.Discount(reference, pillars, reference.AddDays(days), terms);
            Assert.Equal(used, result.UsedPillars);
            if (factor is not null) Near(factor, result.Factor);
            var subset = RateCurveMath.Discount(reference, [.. used.Select(i => pillars[i])], reference.AddDays(days), terms);
            if (used.Length > 0) Assert.Equal(result.Factor, subset.Factor);
        }
        var same = RateCurveMath.Discount(reference, pillars, reference, Continuous);
        Assert.Empty(same.UsedPillars);
        Assert.Equal(D("1"), same.Factor);
        Expect(100, Continuous, null, [0]);
        Expect(500, Continuous, "0.944193025537330858", [0, 1]);
        Expect(730, Continuous, null, [1]);
        Expect(900, Terms("actual_365_fixed", "continuous", extrapolation: "flat_forward"), "0.904688689863042511", [0, 1]);
        Expect(900, Terms("actual_365_fixed", "continuous", extrapolation: "flat_zero"), "0.903846358531547477", [1]);
        Rejects.Code("discount_coverage", () => RateCurveMath.Discount(reference, pillars, reference.AddDays(900), Continuous));
    }

    [Fact(DisplayName = "percent and decimal marks give identical factors")]
    public void PercentAndDecimalMarksGiveIdenticalFactors()
    {
        Assert.Equal(RateCurveMath.DecimalRate(D("0.0425"), "decimal_per_year"), RateCurveMath.DecimalRate(D("4.25"), "percent_per_year"));
        Rejects.Code("rate_domain", () => RateCurveMath.DecimalRate(D("101"), "percent_per_year"));
        Rejects.Code("rate_domain", () => RateCurveMath.DecimalRate(D("1.01"), "decimal_per_year"));
        var negative = RateCurveMath.Factor(RateCurveMath.DecimalRate(D("-0.5"), "percent_per_year"), 365, Continuous);
        Assert.True(negative.CompareTo(D("1")) > 0, "A negative rate must discount above 1.");
    }

    [Fact(DisplayName = "unsupported and coming-soon conventions are refused")]
    public void UnsupportedAndComingSoonConventionsAreRefused()
    {
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("thirty_360", "simple", "log_linear_discount", "none", "decimal_per_year"));
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("actual_360", "semi_annual", "log_linear_discount", "none", "decimal_per_year"));
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("actual_360", "simple", "cubic_spline", "none", "decimal_per_year"));
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("actual_360", "simple", "log_linear_discount", "none", "basis_points"));
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("", "simple", "log_linear_discount", "none", "decimal_per_year"));
        Assert.Contains(RateCurveMath.Choices, c => c.Code == "thirty_360" && !c.Offered);
        Assert.Contains(RateCurveMath.Choices, c => c.Code == "flat_forward" && c.Offered);
    }
}
