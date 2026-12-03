using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

internal static class Rejects
{
    public static void Code(string code, Action action) =>
        Assert.Equal(code, Assert.ThrowsAny<MarketDataException>(action).Code);
}
