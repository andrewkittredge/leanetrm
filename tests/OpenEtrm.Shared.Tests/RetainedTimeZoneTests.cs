using System.Runtime.Serialization;
using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class RetainedTimeZoneTests
{
    private static readonly TimeZoneInfo newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
    private static readonly string rules = newYork.ToSerializedString();

    private static DateTimeOffset Utc(int year, int month, int day, int hour) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);
    private static void Refuses(Action action) => Assert.ThrowsAny<SerializationException>(action);

    [Fact(DisplayName = "retained IANA rules restore exactly with their DST offsets")]
    public void IanaRulesRestoreExactlyWithDstOffsets()
    {
        var restored = RetainedTimeZone.Restore(rules, newYork.Id);
        Assert.Equal(rules, restored.ToSerializedString());
        Assert.Equal(new DateTimeOffset(2020, 12, 18, 16, 0, 0, TimeSpan.FromHours(-5)),
            TimeZoneInfo.ConvertTime(Utc(2020, 12, 18, 21), restored));
        Assert.Equal(TimeSpan.FromHours(-4), restored.GetUtcOffset(Utc(2026, 3, 8, 20)));
        Assert.Equal(TimeSpan.FromHours(-5), restored.GetUtcOffset(Utc(2026, 11, 1, 21)));
        Assert.Equal(rules, RetainedTimeZone.Restore(rules).ToSerializedString());
    }

    [Fact(DisplayName = "changed, mismatched, oversized or unavailable rules refuse")]
    public void ChangedOrUnavailableRulesRefuse()
    {
        Refuses(() => RetainedTimeZone.Restore(rules, "UTC"));
        Refuses(() => RetainedTimeZone.Restore(rules + "invalid", newYork.Id));
        Refuses(() => RetainedTimeZone.Restore("Missing/Zone" + rules[rules.IndexOf(';')..] + "invalid"));
        Refuses(() => RetainedTimeZone.Restore(new string('x', RetainedTimeZone.MaximumRulesLength + 1)));
        Refuses(() => RetainedTimeZone.Restore("invalid"));
    }

    [Theory(DisplayName = "southern-hemisphere and historically changed zones keep their offsets")]
    [InlineData("Australia/Sydney", 2026, 12, 31, 13, 11)]
    [InlineData("America/Eirunepe", 2013, 11, 10, 6, -5)]
    public void OtherZonesKeepTheirOffsets(string id, int year, int month, int day, int hour, int offsetHours)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        Assert.Equal(TimeSpan.FromHours(offsetHours),
            RetainedTimeZone.Restore(zone.ToSerializedString(), zone.Id).GetUtcOffset(Utc(year, month, day, hour)));
    }

    [Fact(DisplayName = "custom rules keep their declared identity and offset")]
    public void CustomRulesKeepIdentityAndOffset()
    {
        var custom = TimeZoneInfo.CreateCustomTimeZone("Fixed;Zone\\A", TimeSpan.FromMinutes(345), "Fixed zone", "Fixed zone");
        var customRules = custom.ToSerializedString();
        Assert.Equal(customRules, RetainedTimeZone.Restore(customRules, custom.Id).ToSerializedString());
        Assert.Equal(TimeSpan.FromMinutes(345), RetainedTimeZone.Restore(customRules).GetUtcOffset(DateTimeOffset.UnixEpoch));
    }
}
