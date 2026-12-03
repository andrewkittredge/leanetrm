using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

internal static class ExactMoneyAssert
{
    public static void Equal(string expected, ExactMoney actual) => Assert.Equal(expected, actual.ToExactString());
}
