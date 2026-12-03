using OpenEtrm.Shared.Collections;
using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class DateSetTests
{
    private static readonly DateOnly from = new(2026, 1, 1);
    private static readonly DateOnly to = new(2026, 2, 1);
    private readonly ImmutablePool<DateSet> pool = new(32);

    private static DateOnly D(int day) => new(2026, 1, day);
    private static DateSet Set(params int[] days) => DateSet.Create(from, to, days.Select(D));

    [Fact(DisplayName = "date sets normalize order and duplicates without changing the caller's data")]
    public void DateSetsNormalizeOrderAndDuplicates()
    {
        var dates = new[] { D(3), D(1), D(3) };
        var set = DateSet.Create(from, to, dates);
        dates[0] = D(20);
        Assert.Equal(2, set.Count); Assert.Equal(D(1), set[0]); Assert.Equal(D(3), set[1]);
        Assert.False(set.Contains(D(20)));
    }

    [Fact(DisplayName = "separate names share one immutable date payload")]
    public void SeparateNamesShareOneDatePayload()
    {
        var a = new NamedDates("Calendar A", pool.Intern(Set(1, 5)));
        var b = new NamedDates("Calendar B", pool.Intern(Set(5, 1, 1)));
        Assert.Same(a.Dates, b.Dates);
        Assert.NotEqual(a, b); Assert.Equal(1, pool.Count);
    }

    [Fact(DisplayName = "coverage is half-open and unknown dates fail instead of becoming open days")]
    public void CoverageIsHalfOpenAndUnknownDatesFail()
    {
        var days = Set(1, 5);
        Assert.True(days.Contains(from)); Assert.False(days.Contains(D(31)));
        Rejects.Code("date_coverage", () => days.Contains(to));
        Rejects.Code("date_coverage", () => days.Contains(from.AddDays(-1)));
        Rejects.Code("date_coverage", () => DateSet.Create(from, to, [to]));
        Rejects.Code("date_coverage", () => DateSet.Create(to, from, []));
    }

    [Fact(DisplayName = "identical dates with different coverage remain different values")]
    public void IdenticalDatesWithDifferentCoverageDiffer()
    {
        var a = pool.Intern(Set(5));
        var b = pool.Intern(DateSet.Create(from, to.AddDays(1), [D(5)]));
        Assert.NotSame(a, b); Assert.NotEqual(a, b);
    }

    [Fact(DisplayName = "union, intersection and difference have set semantics")]
    public void SetOperationsHaveSetSemantics()
    {
        var a = Set(1, 3, 5); var b = Set(3, 4);
        Assert.Equal("1,3,4,5", string.Join(",", a.Union(b).Dates.Select(d => d.Day)));
        Assert.Equal("3", string.Join(",", a.Intersect(b).Dates.Select(d => d.Day)));
        Assert.Equal("1,5", string.Join(",", a.Except(b).Dates.Select(d => d.Day)));
        Assert.Equal(0, a.Except(a).Count);
        Rejects.Code("date_coverage", () => a.Union(DateSet.Create(from, to.AddDays(1), [D(3)])));
    }

    [Fact(DisplayName = "set operations agree with a simple independent oracle for every pair of small sets")]
    public void SetOperationsMatchOracleForSmallSets()
    {
        for (var a = 0; a < 64; a++) for (var b = 0; b < 64; b++)
        {
            var left = Enumerable.Range(1, 6).Where(i => (a & (1 << (i - 1))) != 0).ToArray();
            var right = Enumerable.Range(1, 6).Where(i => (b & (1 << (i - 1))) != 0).ToArray();
            var x = Set(left); var y = Set(right);
            foreach (var (actual, expected) in new[] {
                (x.Union(y), left.Concat(right).Distinct().Order()),
                (x.Intersect(y), left.Where(right.Contains).Order()),
                (x.Except(y), left.Where(i => !right.Contains(i)).Order()) })
                Assert.Equal(string.Join(",", expected), string.Join(",", actual.Dates.Select(d => d.Day)));
        }
    }

    [Fact(DisplayName = "joint both-open calendar includes each source's weekends and exceptions")]
    public void JointCalendarIncludesEachSourcesClosures()
    {
        var a = DateSet.Create(from, to, Enumerable.Range(1, 31).Select(D).Where(d => d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && d != D(19)));
        var b = DateSet.Create(from, to, Enumerable.Range(1, 31).Select(D).Where(d => d.DayOfWeek is not DayOfWeek.Friday and not DayOfWeek.Saturday && d != D(20)));
        var joint = a.Intersect(b);
        Assert.False(joint.Contains(D(18))); Assert.False(joint.Contains(D(19))); Assert.False(joint.Contains(D(20)));
        Assert.Equal(D(21), DateRolling.Adjust(D(16), joint, DateRoll.Following));
        Assert.True(a.Contains(D(20))); Assert.True(b.Contains(D(19)));
    }

    [Fact(DisplayName = "following, preceding and modified following use the supplied business days")]
    public void RollConventionsUseSuppliedBusinessDays()
    {
        var days = DateSet.Create(new(2026, 1, 1), new(2026, 3, 1),
            Enumerable.Range(0, 59).Select(i => from.AddDays(i)).Where(d => d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday));
        Assert.Equal(new DateOnly(2026, 2, 2), DateRolling.Adjust(D(31), days, DateRoll.Following));
        Assert.Equal(D(30), DateRolling.Adjust(D(31), days, DateRoll.Preceding));
        Assert.Equal(D(30), DateRolling.Adjust(D(31), days, DateRoll.ModifiedFollowing));
        Assert.Equal(D(15), DateRolling.Adjust(D(15), days, DateRoll.Following));
        Rejects.Code("roll_convention", () => DateRolling.Adjust(D(15), days, (DateRoll)99));
    }

    [Fact(DisplayName = "rolling preserves separate occurrences that land on the same date")]
    public void RollingPreservesOccurrencesLandingOnSameDate()
    {
        var rolled = DateRolling.AdjustOccurrences([D(3), D(4), D(5)], Set(2, 5, 6), DateRoll.Following);
        Assert.Equal("5,5,5", string.Join(",", rolled.Select(d => d.Day)));
    }

    [Fact(DisplayName = "rolling fails at coverage boundaries without guessing an extra day")]
    public void RollingFailsAtCoverageBoundaries()
    {
        Rejects.Code("no_business_day", () => DateRolling.Adjust(D(31), Set(5), DateRoll.Following));
        Rejects.Code("no_business_day", () => DateRolling.Adjust(D(1), Set(5), DateRoll.Preceding));
        Rejects.Code("date_coverage", () => DateRolling.Adjust(to, Set(5), DateRoll.Following));
        Rejects.Code("no_business_day", () => DateRolling.Adjust(D(31), Set(5), DateRoll.ModifiedFollowing));
        Rejects.Code("roll_convention", () => DateRolling.AdjustOccurrences([], Set(5), 0));
    }

    private sealed record NamedDates(string Name, DateSet Dates);
}
