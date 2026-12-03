using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class UserTimeTests
{
    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute = 0, int second = 0) =>
        new(year, month, day, hour, minute, second, TimeSpan.Zero);

    [Fact(DisplayName = "an unambiguous local time resolves to one instant with its offset")]
    public void UnambiguousLocalTimeResolvesToOneInstant()
    {
        var winter = UserTime.Inspect("2020-12-18T10:00", "America/Chicago");
        var only = Assert.Single(winter);
        Assert.Equal(Utc(2020, 12, 18, 16), only.Instant);
        Assert.Equal("-06:00", only.Offset);
    }

    [Fact(DisplayName = "a repeated local time reports both instants in order")]
    public void RepeatedLocalTimeReportsBothInstants()
    {
        var fold = UserTime.Inspect("2026-11-01T01:30", "America/Chicago");
        Assert.Equal(2, fold.Length);
        Assert.Equal(Utc(2026, 11, 1, 6, 30), fold[0].Instant);
        Assert.Equal(Utc(2026, 11, 1, 7, 30), fold[1].Instant);
    }

    [Fact(DisplayName = "nonexistent times, unknown zones and offset-bearing text are rejected")]
    public void InvalidLocalTimesAreRejected()
    {
        Rejects.Code("time_nonexistent", () => UserTime.Inspect("2026-03-08T02:30", "America/Chicago"));
        Rejects.Code("time_zone", () => UserTime.Inspect("2020-12-18T10:00", "missing/zone"));
        Rejects.Code("time_format", () => UserTime.Inspect("2020-12-18T10:00Z", "America/Chicago"));
    }

    [Fact(DisplayName = "seconds and a quarter-hour zone offset convert exactly")]
    public void SecondsAndQuarterHourOffsetsConvertExactly() =>
        Assert.Equal(Utc(2020, 12, 18, 18, 30, 30), UserTime.Inspect("2020-12-19T00:15:30", "Asia/Kathmandu")[0].Instant);

    // Independent UTC boundaries: the short and long local days end at different offsets.
    [Fact(DisplayName = "end of day follows the zone offset on short and long local days")]
    public void EndOfDayFollowsZoneOffsetOnTransitionDays()
    {
        Assert.Equal(Utc(2026, 3, 9, 5).AddTicks(-10), UserTime.EndOfDay(new DateOnly(2026, 3, 8), "America/Chicago"));
        Assert.Equal(Utc(2026, 11, 2, 6).AddTicks(-10), UserTime.EndOfDay(new DateOnly(2026, 11, 1), "America/Chicago"));
        Rejects.Code("time_zone", () => UserTime.EndOfDay(new DateOnly(2026, 1, 1), "missing/zone"));
    }
}
