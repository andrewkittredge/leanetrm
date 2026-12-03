using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class DiscountInterpolationTests
{
    private static readonly DateOnly Start = new(2040, 1, 1);

    private static string At(string left, string right, int elapsed, int days) =>
        DiscountInterpolation.Factor(Start, ExactDecimal.Parse(left), Start.AddDays(days), ExactDecimal.Parse(right), Start.AddDays(elapsed), DiscountInterpolation.Policy).ToString();

    // Independent Decimal log/exp evaluations at both 90 and 150 digits,
    // rounded once to 18 places with ties to even. Tiny factors straddle
    // half-integer scaled roots; wide factors exercise the maximum span.
    [Theory(DisplayName = "exact geometric roots retain tiny, near-half, large and maximum-span oracles")]
    [InlineData("0.000000000000000002", "0.000000000000000003", 1, 2, "0.000000000000000002")]
    [InlineData("0.000000000000000002", "0.000000000000000004", 1, 2, "0.000000000000000003")]
    [InlineData("0.000000000000000003", "0.000000000000000004", 1, 2, "0.000000000000000003")]
    [InlineData("0.000000000000000002", "0.000000000000000007", 1, 2, "0.000000000000000004")]
    [InlineData("0.000000000000000002", "0.000000000000000008", 1, 2, "0.000000000000000004")]
    [InlineData("4", "9", 1, 2, "6")]
    [InlineData("0.99", "0.81", 1829, 3660, "0.895537792648752452")]
    [InlineData("0.000000000000000001", "100000000000000000", 1, 3660, "0.000000000000000001")]
    [InlineData("0.000000000000000001", "100000000000000000", 3659, 3660, "97822139789254169.320134379029449697")]
    [InlineData("100000000000000000", "0.000000000000000001", 1829, 3659, "0.31972951399249642")]
    [InlineData("0.000000000000000001", "0.000000000000000002", 17, 31, "0.000000000000000001")]
    [InlineData("99999999999999999.999999999999999999", "100000000000000000", 1829, 3660, "99999999999999999.999999999999999999")]
    [InlineData("0.924", "0.89", 11, 365, "0.922956604487476582")]
    [InlineData("0.924", "0.89", 29, 366, "0.921259268526428165")]
    public void ExactGeometricRootsMatchTheOracle(string left, string right, int elapsed, int days, string expected) =>
        Assert.Equal(expected, At(left, right, elapsed, days));

    [Fact(DisplayName = "log discount interpolation matches independent high precision midpoint and unequal-day oracles")]
    public void MidpointAndUnequalDayOracles()
    {
        Assert.Equal("0.969793792514676802", At("0.99", "0.95", 1, 2));
        Assert.Equal("0.967860375643978351", At("0.99", "0.95", 17, 31));
        Assert.Equal("1.026952802995532224", At("1.01", "1.05", 3, 7));
        Assert.Equal("0.9", At("1", "0.81", 1, 2));
        Assert.Equal("0.94506585697270284", At("0.952380952380952381", "0.909090909090909091", 30, 181));
    }

    [Fact(DisplayName = "log interpolation retains endpoints and small exact geometric roots")]
    public void EndpointsAndSmallExactRoots()
    {
        Assert.Equal("0.999999999999999999", At("0.999999999999999999", "0.81", 0, 2));
        Assert.Equal("0.81", At("1", "0.81", 2, 2));
        Assert.Equal("0.000000000000000002", At("0.000000000000000001", "0.000000000000000004", 1, 2));
        Assert.Equal("0.000000000000000004", At("0.000000000000000002", "0.000000000000000008", 1, 2));
    }

    [Fact(DisplayName = "log interpolation rejects extrapolation missing policy nonpositive factors and oversized spans")]
    public void RejectsExtrapolationMissingPolicyNonpositiveFactorsAndOversizedSpans()
    {
        var one = ExactDecimal.Parse("1");
        Rejects.Code("discount_interpolation", () => DiscountInterpolation.Factor(Start, one, Start.AddDays(2), one, Start.AddDays(3), DiscountInterpolation.Policy));
        Rejects.Code("discount_interpolation", () => DiscountInterpolation.Factor(Start, one, Start.AddDays(2), one, Start, ""));
        Rejects.Code("discount_interpolation", () => DiscountInterpolation.Factor(Start, default, Start.AddDays(2), one, Start.AddDays(1), DiscountInterpolation.Policy));
        Rejects.Code("discount_interpolation", () => DiscountInterpolation.Factor(Start, one, Start, one, Start, DiscountInterpolation.Policy));
        Rejects.Code("discount_interpolation", () => DiscountInterpolation.Factor(Start, one, Start.AddDays(DiscountInterpolation.MaximumPillarDays + 1), one, Start.AddDays(1), DiscountInterpolation.Policy));
    }
}
