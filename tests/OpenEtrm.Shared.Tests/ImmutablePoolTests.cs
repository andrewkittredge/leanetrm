using OpenEtrm.Shared.Collections;
using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class ImmutablePoolTests
{
    private static DateSet Set(params int[] days) =>
        DateSet.Create(new(2026, 1, 1), new(2026, 2, 1), days.Select(day => new DateOnly(2026, 1, day)));

    [Fact(DisplayName = "interning checks equality even when hashes collide")]
    public void InterningChecksEqualityWhenHashesCollide()
    {
        var collisions = new ImmutablePool<Collision>(4);
        var a = collisions.Intern(new(1)); var b = collisions.Intern(new(2));
        Assert.NotSame(a, b); Assert.Same(a, collisions.Intern(new(1)));
    }

    [Fact(DisplayName = "concurrent interning publishes one complete shared instance")]
    public void ConcurrentInterningPublishesOneInstance()
    {
        var concurrent = new ImmutablePool<DateSet>(4);
        var values = new DateSet[128];
        Parallel.For(0, values.Length, i => values[i] = concurrent.Intern(Set(1, 5, 20)));
        Assert.All(values, value => Assert.Same(values[0], value)); Assert.Equal(1, concurrent.Count);
    }

    [Fact(DisplayName = "pools are bounded and explicitly scoped, with no global sharing")]
    public void PoolsAreBoundedAndExplicitlyScoped()
    {
        var a = new ImmutablePool<DateSet>(1); var first = a.Intern(Set(1));
        Assert.Same(first, a.Intern(Set(1)));
        Assert.ThrowsAny<InvalidOperationException>(() => a.Intern(Set(2)));
        var b = new ImmutablePool<DateSet>(1);
        Assert.NotSame(first, b.Intern(Set(1)));
    }

    private sealed record Collision(int Value)
    {
        public override int GetHashCode() => 1;
    }
}
