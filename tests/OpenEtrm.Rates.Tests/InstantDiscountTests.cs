using System.Collections.Immutable;
using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class InstantDiscountTests
{
    private static readonly DateOnly Date = new(2031, 1, 1);
    private static readonly DateTimeOffset Midnight = new(Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
    private static readonly RateConventionSet Conventions = RateConventionSet.Parse("actual_360", "simple", "log_linear_discount", "none", "decimal_per_year");
    private static readonly ImmutableArray<RatePillarRate> Rates = [new(Date.AddDays(1), ExactDecimal.Parse("0.36"))];
    private static readonly ImmutableArray<DateOnly> Geometry = [Date.AddDays(1), Date.AddDays(2), Date.AddDays(4), Date.AddDays(8)];

    private static RateInstantDiscount Value(DateTimeOffset at, DateTimeOffset payment, ImmutableArray<RatePillarRate>? selected = null) =>
        RateCurveMath.InstantDiscount(Date, selected ?? Rates, new(at, payment, RateDiscountTiming.Version), Conventions);
    private static void Factor(string expected, RateInstantDiscount value) => Assert.Equal(expected, value.Factor.ToString());
    private static void Demand(DateOnly query, int[] expected, RateConventionSet? profile = null) =>
        Assert.Equal(expected, RateCurveMath.RequiredPillars(Date, Geometry, query, profile ?? Conventions));

    // The dated endpoint is round_18(1000/1001). Intraday factors use exact
    // rational UTC-day weights and one final half-even ratio rounding.
    [Fact(DisplayName = "exact-instant discounts: explicit UTC-day factors, same-day carry, exact endpoints and negative rates")]
    public void FactorsUseExactUtcDayWeights()
    {
        Factor("0.999500374718960779", Value(Midnight.AddHours(6), Midnight.AddHours(18)));
        Factor("0.999000999000999001", Value(Midnight, Midnight.AddDays(1)));
        Factor("0.999500249875062469", Value(Midnight.AddHours(12), Midnight.AddDays(1)));
        Factor("1.000050003750281271", Value(Midnight.AddHours(6), Midnight.AddHours(18), [new(Date.AddDays(1), ExactDecimal.Parse("-0.036"))]));
        Factor("1", Value(Midnight.AddHours(6), Midnight.AddHours(18), [new(Date.AddDays(1), ExactDecimal.Parse("0"))]));
    }

    [Fact(DisplayName = "exact-instant discounts: complete evidence retains every consumed dated node and pillar")]
    public void EvidenceRetainsEveryConsumedNodeAndPillar()
    {
        var result = Value(Midnight.AddHours(6), Midnight.AddHours(18));
        Assert.Equal([0], result.UsedPillars);
        Assert.Equal([Date, Date.AddDays(1)], result.Nodes.Select(n => n.Date));
    }

    [Fact(DisplayName = "exact-instant discounts: coverage, context and timing boundaries are refused")]
    public void CoverageContextAndTimingBoundariesAreRefused()
    {
        Rejects.Code("discount_coverage", () => Value(Midnight.AddHours(6), Midnight.AddDays(1).AddMicroseconds(1)));
        Rejects.Code("discount_context", () => Value(Midnight.AddHours(6), Midnight.AddHours(6)));
        Rejects.Code("discount_context", () => Value(Midnight.AddHours(-1), Midnight.AddHours(6)));
        Rejects.Code("discount_context", () => Value(Midnight.AddTicks(1), Midnight.AddHours(6)));
        Rejects.Code("discount_timing", () => RateCurveMath.InstantDiscount(Date, Rates, new(Midnight, Midnight.AddHours(1), "guess"), Conventions));
    }

    [Fact(DisplayName = "exact-instant discounts: a query selects only its native rate bracket")]
    public void QuerySelectsOnlyItsNativeRateBracket()
    {
        Demand(Date, []); Demand(Date.AddDays(1), [0]); Demand(Date.AddDays(2), [1]); Demand(Date.AddDays(3), [1, 2]);
        Demand(Date.AddDays(9), [3], Conventions with { Extrapolation = "flat_zero" });
        Demand(Date.AddDays(9), [2, 3], Conventions with { Extrapolation = "flat_forward" });
        Rejects.Code("discount_coverage", () => Demand(Date.AddDays(9), []));
    }
}
