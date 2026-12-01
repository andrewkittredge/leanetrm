using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.MarketData.Fx;

public sealed record FxScheduledRelease(DateTimeOffset Anchor,DateTimeOffset ReleaseAt);

public sealed class FxFixingSchedule
{
    public const string FinalMid="fx_scheduled_final_mid_v1",FrozenCarry="fx_scheduled_gap_frozen_curves_v1";
    public const int MaximumAgeHours=168;
    public ReferenceKey Key{get;}
    public CalendarDefinition Calendar{get;}
    public PowerClock Clock{get;}
    public TimeOnly AnchorTime{get;}
    public TimeOnly ReleaseTime{get;}
    public FxFixingSchedule(ReferenceKey key,CalendarDefinition calendar,PowerClock clock,TimeOnly anchorTime,TimeOnly releaseTime,
        string fixingPolicy,string carryPolicy)
    {
        if(fixingPolicy!=FinalMid||carryPolicy!=FrozenCarry||calendar is null||clock is null||releaseTime<anchorTime||
            key.Revision.CatalogId==Guid.Empty||key.Revision.RevisionId==Guid.Empty||string.IsNullOrWhiteSpace(key.Code))
            throw new MarketDataException("fx_fixing_policy","Select the named publication calendar, captured clock, same-day anchor/release times and supported fixing/carry policies.");
        Key=key;Calendar=calendar;Clock=clock;AnchorTime=anchorTime;ReleaseTime=releaseTime;
    }
    // The schedule decides which release is due, independently of the bundles
    // actually present. Missing an expected release can never select an older one.
    public FxScheduledRelease Expected(DateTimeOffset at)
    {
        if(!TradingInstant.IsSupported(at))throw new MarketDataException("fx_date","Supply an exact UTC conversion instant.");
        var day=Clock.OperatingDate(at);
        Calendar.RequireCoverage(day,day.AddDays(1));
        for(var n=0;n<=8;n++,day=day.AddDays(-1))
        {
            Calendar.RequireCoverage(day,day.AddDays(1));
            if(!Calendar.BusinessDays.Contains(day))continue;
            var release=Clock.AtLocal(day,ReleaseTime).ToUniversalTime();
            if(release>at)continue;
            var anchor=Clock.AtLocal(day,AnchorTime).ToUniversalTime();
            RequireAge(anchor,at);
            return new(anchor,release);
        }
        throw new MarketDataException("fx_carry_age","No scheduled bundle lies within the selected 168-hour carry ceiling.");
    }
    public void RequireAge(DateTimeOffset anchor,DateTimeOffset at)
    {
        if(!TradingInstant.IsSupported(anchor)||!TradingInstant.IsSupported(at)||at<anchor||at-anchor>TimeSpan.FromHours(MaximumAgeHours))
            throw new MarketDataException("fx_carry_age","The original bundle anchor must be at or before conversion, no more than 168 elapsed hours earlier.");
    }
}
