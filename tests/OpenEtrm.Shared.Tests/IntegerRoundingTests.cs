using System.Numerics;
using OpenEtrm.Shared.Numerics;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class IntegerRoundingTests
{
    [Theory(DisplayName = "signed quotients agree with an independent decimal oracle")]
    [InlineData(MidpointRounding.ToEven)]
    [InlineData(MidpointRounding.AwayFromZero)]
    public void SignedQuotientsMatchDecimalOracle(MidpointRounding rule)
    {
        for (var denominator = 1; denominator <= 31; denominator++)
        for (var numerator = -300; numerator <= 300; numerator++)
        {
            var expected = new BigInteger(decimal.Round(numerator / (decimal)denominator, 0, rule));
            Assert.Equal(expected, IntegerRounding.RoundQuotient(numerator, denominator, rule));
        }
    }

    [Theory(DisplayName = "large ties round by the explicit rule without overflow")]
    [InlineData(-1)]
    [InlineData(1)]
    public void LargeTiesRoundByExplicitRule(int sign)
    {
        var even = BigInteger.Pow(10, 300);
        Assert.Equal(sign * even, IntegerRounding.RoundQuotient(sign * (2 * even + 1), 2, MidpointRounding.ToEven));
        Assert.Equal(sign * (even + 2), IntegerRounding.RoundQuotient(sign * (2 * even + 3), 2, MidpointRounding.ToEven));
        Assert.Equal(sign * (even + 1), IntegerRounding.RoundQuotient(sign * (2 * even + 1), 2, MidpointRounding.AwayFromZero));
        Assert.Equal(sign * (even / 3), IntegerRounding.RoundQuotient(sign * even, 3, MidpointRounding.ToEven));
    }

    [Theory(DisplayName = "a non-positive denominator or unsupported tie policy is rejected")]
    [InlineData(0, MidpointRounding.ToEven)]
    [InlineData(-1, MidpointRounding.ToEven)]
    [InlineData(2, MidpointRounding.ToZero)]
    [InlineData(2, (MidpointRounding)99)]
    public void InvalidDenominatorOrPolicyIsRejected(int denominator, MidpointRounding rule) =>
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => IntegerRounding.RoundQuotient(1, denominator, rule));
}
