using System.Numerics;
using OpenEtrm.Shared.Numerics;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class SignedRatioTests
{
    private static readonly BigInteger large = BigInteger.Pow(10, 1400) + 1;

    [Fact(DisplayName = "arithmetic agrees with an exhaustive cross-product oracle for small fractions")]
    public void ArithmeticMatchesExhaustiveOracle()
    {
        for (var a = -7; a <= 7; a++)
        for (var b = 1; b <= 9; b++)
        for (var c = -7; c <= 7; c++)
        for (var d = 1; d <= 9; d++)
        {
            var left = new SignedRatio(a, b); var right = new SignedRatio(c, d);
            IsReduced(left + right, a * d + c * b, b * d);
            IsReduced(left - right, a * d - c * b, b * d);
            IsReduced(left * right, a * c, b * d);
        }
    }

    [Fact(DisplayName = "large terms cancel exactly")]
    public void LargeTermsCancelExactly()
    {
        IsReduced(new SignedRatio(1, large) + new SignedRatio(large - 1, large), 1, 1);
        IsReduced(new SignedRatio(large, 3) * new SignedRatio(3, large), 1, 1);
        IsReduced(new SignedRatio(-large, 7) - new SignedRatio(-large, 7), 0, 1);
    }

    [Fact(DisplayName = "terminating fractions project exactly and nonterminating values are not rounded")]
    public void OnlyTerminatingFractionsProjectToIntegers()
    {
        Assert.True(new SignedRatio(-3, 8).TryScaleToInteger(1000, out var exact));
        Assert.Equal(-375, exact);
        Assert.False(new SignedRatio(1, 3).TryScaleToInteger(BigInteger.Pow(10, 18), out _));
    }

    [Fact(DisplayName = "an uninitialized ratio fails with an invalid denominator")]
    public void UninitializedRatioIsRejected()
    {
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => default(SignedRatio) + default(SignedRatio));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => default(SignedRatio) * SignedRatio.Zero);
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => SignedRatio.Zero * default(SignedRatio));
        Assert.ThrowsAny<ArgumentOutOfRangeException>(() => default(SignedRatio).TryScaleToInteger(100, out _));
    }

    private static void IsReduced(SignedRatio value, BigInteger numerator, BigInteger denominator)
    {
        Assert.True(value.Denominator > 0);
        Assert.Equal(numerator * value.Denominator, value.Numerator * denominator);
        Assert.Equal(BigInteger.One, BigInteger.GreatestCommonDivisor(value.Numerator, value.Denominator));
    }
}
