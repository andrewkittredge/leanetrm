using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

internal static class Rejects
{
    public static void Code(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<TemporalException>(action).Code);
}
