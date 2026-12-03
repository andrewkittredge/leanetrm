using OpenEtrm.Shared.Configuration;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class ConnectionBudgetTests
{
    private static readonly ConnectionBudget ceiling = new(5, 30, 8);

    [Fact(DisplayName = "connection budgets retain explicit operating values and enforce each caller's qualified ceiling")]
    public void BudgetsMustBePositiveAndWithinCeiling()
    {
        Assert.True(new ConnectionBudget(2, 3, 4).IsWithin(ceiling));
        Assert.False(new ConnectionBudget(0, 3, 4).IsWithin(ceiling));
        Assert.False(new ConnectionBudget(2, 31, 4).IsWithin(ceiling));
        Assert.False(new ConnectionBudget(2, 3, 9).IsWithin(ceiling));
    }
}
