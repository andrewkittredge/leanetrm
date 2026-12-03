using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class BitemporalTests
{
    private static readonly DateOnly from = new(2021, 1, 1);
    private static readonly DateOnly to = new(2021, 4, 1);
    private static readonly DateTimeOffset known = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "bitemporal ranges are half-open in both effective and knowledge time")]
    public void RangesAreHalfOpen()
    {
        var range = new BitemporalRange(from, to, known, known.AddHours(1));
        Assert.True(range.Contains(from, known));
        Assert.False(range.Contains(to, known));
        Assert.False(range.Contains(from, known.AddHours(1)));
        Assert.False(range.Contains(from.AddDays(-1), known));
    }

    [Fact(DisplayName = "reversed effective dates are rejected")]
    public void ReversedEffectiveDatesAreRejected() =>
        Rejects.Code("temporal_interval", () => new BitemporalRange(to, from, known, known.AddHours(1)));

    [Fact(DisplayName = "reversed knowledge instants are rejected")]
    public void ReversedKnowledgeInstantsAreRejected() =>
        Rejects.Code("temporal_interval", () => new BitemporalRange(from, to, known.AddHours(1), known));

    [Fact(DisplayName = "a knowledge instant with a non-UTC offset is rejected")]
    public void NonUtcKnowledgeInstantIsRejected() =>
        Rejects.Code("temporal_interval", () => new BitemporalRange(from, to, known.ToOffset(TimeSpan.FromHours(1)), known.AddHours(1)));
}
