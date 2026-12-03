using OpenEtrm.Shared.Collections;
using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class UtcGridTests
{
    private static readonly TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("synthetic_clock_v1", TimeSpan.FromHours(-5), "Synthetic clock", "Standard", "Daylight",
        [TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new(2026, 1, 1), new(2026, 12, 31), TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 8),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1))]);

    private static DateTimeOffset U(int day, int hour = 0) => new(2026, 3, day, hour, 0, 0, TimeSpan.Zero);

    [Fact(DisplayName = "UTC grids retain exact boundaries and share by complete geometry")]
    public void UtcGridsRetainBoundariesAndShareByGeometry()
    {
        var grids = new ImmutablePool<UtcGrid>(4);
        var a = grids.Intern(UtcGrid.Uniform(U(1), U(2), TimeSpan.FromHours(1), 24));
        var boundaries = Enumerable.Range(0, 25).Select(i => U(1).AddHours(i)).ToArray();
        var b = grids.Intern(UtcGrid.Create(boundaries)); boundaries[1] = U(1).AddMinutes(1);
        Assert.Same(a, b); Assert.Equal(24, a.Count); Assert.Equal(U(1, 1), a.Start(1)); Assert.Equal(U(2), a.End(23));
        Assert.Equal(TimeSpan.TicksPerHour, a.DurationTicks(0));
    }

    [Fact(DisplayName = "grid creation rejects invalid order, offsets, alignment and excessive size")]
    public void GridCreationRejectsInvalidInput()
    {
        Rejects.Code("grid_boundaries", () => UtcGrid.Create([U(1)]));
        Rejects.Code("grid_boundaries", () => UtcGrid.Create([U(1), U(1)]));
        Rejects.Code("grid_boundaries", () => UtcGrid.Create([U(2), U(1)]));
        Rejects.Code("grid_utc", () => UtcGrid.Create([U(1).ToOffset(TimeSpan.FromHours(1)), U(2)]));
        Rejects.Code("grid_alignment", () => UtcGrid.Uniform(U(1), U(2).AddMinutes(1), TimeSpan.FromHours(1), 25));
        Rejects.Code("grid_size", () => UtcGrid.Uniform(U(1), U(2), TimeSpan.FromMinutes(1), 24));
        Rejects.Code("grid_alignment", () => UtcGrid.Uniform(U(1), U(2), TimeSpan.Zero, 24));
    }

    [Fact(DisplayName = "TOU slot masks retain exact durations and canonical sharing")]
    public void SlotMasksRetainDurationsAndCanonicalSharing()
    {
        var grid = UtcGrid.Uniform(U(1), U(2), TimeSpan.FromHours(1), 24);
        var masks = new ImmutablePool<UtcSelection>(4);
        var a = masks.Intern(grid.Select([7, 8, 8, 9])); var b = masks.Intern(grid.Select([9, 7, 8]));
        Assert.Same(a, b); Assert.Equal(3, a.Count); Assert.Equal(3 * TimeSpan.TicksPerHour, a.DurationTicks);
        Assert.True(a.Contains(7)); Assert.False(a.Contains(6));
        Rejects.Code("grid_slot", () => grid.Select([24]));
        Rejects.Code("grid_slot", () => a.Contains(-1));
        Assert.Equal(0L, grid.Select([]).DurationTicks);
    }

    [Fact(DisplayName = "equal mask bits on different grids are not equivalent selections")]
    public void EqualMaskBitsOnDifferentGridsDiffer()
    {
        var a = UtcGrid.Uniform(U(1), U(2), TimeSpan.FromHours(1), 24).Select([7]);
        var b = UtcGrid.Uniform(U(2), U(3), TimeSpan.FromHours(1), 24).Select([7]);
        Assert.NotEqual(a, b);
    }

    [Fact(DisplayName = "mask word boundaries and caller mutations cannot change selected slots")]
    public void MaskWordBoundariesSurviveCallerMutation()
    {
        var grid = UtcGrid.Uniform(U(1), U(8), TimeSpan.FromHours(1), 168);
        var slots = new[] { 0, 63, 64, 65, 127, 167 };
        var expected = slots.ToHashSet(); var mask = grid.Select(slots);
        slots[0] = 20;
        Assert.Equal(6, mask.Count); Assert.Equal(6 * TimeSpan.TicksPerHour, mask.DurationTicks);
        for (var i = 0; i < 168; i++) Assert.Equal(expected.Contains(i), mask.Contains(i));
        Rejects.Code("grid_slot", () => grid.Start(168));
        Rejects.Code("grid_slot", () => grid.End(-1));
        Rejects.Code("grid_slot", () => grid.DurationTicks(168));
    }

    [Fact(DisplayName = "subhourly and split intervals never become rounded whole hours")]
    public void SubhourlyIntervalsAreNeverRoundedToHours()
    {
        var grid = UtcGrid.Create([U(1), U(1).AddMinutes(30), U(1).AddHours(2)]);
        Assert.Equal(TimeSpan.TicksPerMinute * 30, grid.Select([0]).DurationTicks);
        Assert.Equal(TimeSpan.TicksPerMinute * 90, grid.Select([1]).DurationTicks);
        Assert.Equal(TimeSpan.TicksPerHour * 2, grid.Select([0, 1]).DurationTicks);
        var quarters = UtcGrid.Uniform(U(1), U(2), TimeSpan.FromMinutes(15), 96);
        Assert.Equal(96, quarters.Count);
    }

    [Fact(DisplayName = "explicit spring grid preserves a 23-hour operating day and the missing local hour")]
    public void SpringGridPreservesTwentyThreeHourDay()
    {
        var grid = UtcGrid.Uniform(new(2026, 3, 8, 5, 0, 0, TimeSpan.Zero), new(2026, 3, 9, 4, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(1), 25);
        Assert.Equal(23, grid.Count);
        Assert.Equal(0, Enumerable.Range(0, grid.Count).Count(i => TimeZoneInfo.ConvertTime(grid.Start(i), zone).Hour == 2));
        Assert.Equal(23 * TimeSpan.TicksPerHour, grid.Select(Enumerable.Range(0, grid.Count).ToArray()).DurationTicks);
    }

    [Fact(DisplayName = "explicit autumn grid preserves both repeated hours as distinct UTC slots")]
    public void AutumnGridPreservesBothRepeatedHours()
    {
        var grid = UtcGrid.Uniform(new(2026, 11, 1, 4, 0, 0, TimeSpan.Zero), new(2026, 11, 2, 5, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(1), 25);
        var repeated = Enumerable.Range(0, grid.Count).Where(i => TimeZoneInfo.ConvertTime(grid.Start(i), zone).Hour == 1).ToArray();
        Assert.Equal(25, grid.Count); Assert.Equal(2, repeated.Length);
        Assert.NotEqual(grid.Start(repeated[0]), grid.Start(repeated[1]));
        Assert.Equal(2 * TimeSpan.TicksPerHour, grid.Select(repeated).DurationTicks);
    }
}
