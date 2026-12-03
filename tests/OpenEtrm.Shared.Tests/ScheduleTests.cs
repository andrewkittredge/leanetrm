using OpenEtrm.Shared.Temporal;
using Xunit;

namespace OpenEtrm.Shared.Tests;

public sealed class ScheduleTests
{
    private static readonly DateOnly from = new(2026, 1, 1);
    private static readonly DateOnly to = new(2026, 5, 1);
    private static readonly DateSet calendar = DateSet.Create(from, to, Enumerable.Range(0, to.DayNumber - from.DayNumber).Select(from.AddDays)
        .Where(d => d.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && d != new DateOnly(2026, 1, 19)));

    [Fact(DisplayName = "business-day shifts count strictly beyond base without pre-adjustment")]
    public void BusinessDayShiftsCountBeyondBase()
    {
        Assert.Equal(new DateOnly(2026,1,20), DateRolling.Advance(new(2026,1,17),calendar,1));
        Assert.Equal(new DateOnly(2026,1,16), DateRolling.Advance(new(2026,1,18),calendar,-1));
        Assert.Equal(new DateOnly(2026,1,21), DateRolling.Advance(new(2026,1,16),calendar,2));
        Rejects.Code("business_offset",()=>DateRolling.Advance(from,calendar,0));
        Rejects.Code("no_business_day",()=>DateRolling.Advance(new(2026,4,30),calendar,1));
        Rejects.Code("date_coverage",()=>DateRolling.Advance(to,calendar,-1));
    }

    [Fact(DisplayName = "business-day movement agrees with a direct ordered-date oracle")]
    public void BusinessDayMovementMatchesOrderedDateOracle()
    {
        for(var i=0;i<to.DayNumber-from.DayNumber;i++)
        {
            var date=from.AddDays(i);
            foreach(var shift in new[]{-5,-2,-1,1,2,5})
            {
                var candidates=calendar.Dates.Where(d=>shift>0?d>date:d<date);
                if(shift<0)candidates=candidates.Reverse();
                var expected=candidates.Skip(Math.Abs(shift)-1).Take(1).ToArray();
                if(expected.Length==0)Rejects.Code("no_business_day",()=>DateRolling.Advance(date,calendar,shift));
                else Assert.Equal(expected[0], DateRolling.Advance(date,calendar,shift));
            }
        }
    }

    [Fact(DisplayName = "daily calendar dates include every day inclusively")]
    public void DailyCalendarDatesAreInclusive()
    {
        var days=DailyDates.Generate(new(2026,1,1),new(2026,1,10),DailyDays.Calendar,null);
        Assert.Equal(10, days.Length);Assert.Equal(new DateOnly(2026,1,1), days[0].Date);Assert.Equal(new DateOnly(2026,1,10), days[^1].Date);
        Assert.True(days.Any(d=>d.Date==new DateOnly(2026,1,3)), "A calendar daily rule skipped a weekend day");
    }

    [Fact(DisplayName = "daily business dates follow the calendar's open days")]
    public void DailyBusinessDatesFollowOpenDays()
    {
        var days=DailyDates.Generate(new(2026,1,1),new(2026,1,31),DailyDays.Business,calendar);
        Assert.True(days.Select(d=>d.Date).SequenceEqual(calendar.Dates.Where(d=>d<=new DateOnly(2026,1,31))), "Business days differ from the calendar");
        Assert.False(days.Any(d=>d.Date==new DateOnly(2026,1,19)), "A closed day was generated");
    }

    [Fact(DisplayName = "a business daily rule needs a calendar covering its range")]
    public void BusinessDailyRuleNeedsCoveringCalendar()
    {
        Rejects.Code("no_business_day",()=>DailyDates.Generate(new(2026,1,1),new(2026,6,30),DailyDays.Business,calendar));
        Rejects.Code("no_business_day",()=>DailyDates.Generate(new(2025,12,1),new(2026,1,30),DailyDays.Business,calendar));
        Rejects.Code("daily_definition",()=>DailyDates.Generate(new(2026,1,1),new(2026,1,30),DailyDays.Business,null));
    }

    [Fact(DisplayName = "daily bounds are explicit and at most 100 years")]
    public void DailyBoundsAreExplicit()
    {
        Rejects.Code("daily_definition",()=>DailyDates.Generate(new(2026,1,2),new(2026,1,1),DailyDays.Calendar,null));
        Assert.Equal(DailyDates.MaximumDays, DailyDates.Generate(new(2000,1,1),new DateOnly(2000,1,1).AddDays(DailyDates.MaximumDays-1),DailyDays.Calendar,null).Length);
        Rejects.Code("daily_definition",()=>DailyDates.Generate(new(2000,1,1),new DateOnly(2000,1,1).AddDays(DailyDates.MaximumDays),DailyDays.Calendar,null));
        Rejects.Code("daily_definition",()=>DailyDates.Generate(new(2026,1,1),new(2026,1,2),(DailyDays)9,null));
    }

    [Fact(DisplayName = "unadjusted and modified preceding retain their explicit semantics")]
    public void UnadjustedAndModifiedPrecedingKeepTheirSemantics()
    {
        Assert.Equal(new DateOnly(2026,2,1), DateRolling.Adjust(new(2026,2,1),calendar,DateRoll.Unadjusted));
        Rejects.Code("date_coverage",()=>DateRolling.Adjust(to,calendar,DateRoll.Unadjusted));
        Assert.Equal(new DateOnly(2026,2,2), DateRolling.Adjust(new(2026,2,1),calendar,DateRoll.ModifiedPreceding));
    }

    [Fact(DisplayName = "monthly anchors do not drift after a short month")]
    public void MonthlyAnchorsDoNotDriftAfterShortMonth()
    {
        var result=MonthlyDates.Generate(new(2026,1,1),new(2026,3,1),MonthlyAnchor.DayOfMonth,31,ShortMonth.Clamp,DateRoll.Unadjusted,calendar);
        Assert.Equal("2026-01-31,2026-02-28,2026-03-31", string.Join(",",result.Select(d=>d.Date.ToString("yyyy-MM-dd"))));
        Assert.Equal(new DateOnly(2026,2,1), result[1].Month);
        Rejects.Code("short_month",()=>MonthlyDates.Generate(new(2026,1,1),new(2026,3,1),MonthlyAnchor.DayOfMonth,31,ShortMonth.Reject,DateRoll.Unadjusted,calendar));
    }

    [Fact(DisplayName = "month end is an explicit anchor and adjustment preserves source dates")]
    public void MonthEndIsExplicitAndAdjustmentKeepsSourceDates()
    {
        var result=MonthlyDates.Generate(new(2026,1,1),new(2026,2,1),MonthlyAnchor.MonthEnd,null,ShortMonth.NotApplicable,DateRoll.ModifiedFollowing,calendar);
        Assert.Equal(new DateOnly(2026,1,31), result[0].Unadjusted);Assert.Equal(new DateOnly(2026,1,30), result[0].Date);
        Assert.Equal(new DateOnly(2026,2,27), result[1].Date);
        Rejects.Code("monthly_definition",()=>MonthlyDates.Generate(from,new(2026,2,1),MonthlyAnchor.MonthEnd,31,ShortMonth.Clamp,DateRoll.Following,calendar));
        Rejects.Code("monthly_definition",()=>MonthlyDates.Generate(from,new(2026,2,2),MonthlyAnchor.MonthEnd,null,ShortMonth.NotApplicable,DateRoll.Following,calendar));
    }

    [Fact(DisplayName = "date references parse only the bounded explicit grammar")]
    public void DateReferencesParseOnlyBoundedGrammar()
    {
        var p=DateReference.Parse("oe.ng[2] - 3bd");Assert.Equal("oe.ng", p.Symbol);Assert.Equal(2, p.Index);Assert.Equal(-3, p.BusinessDays);
        Assert.Null(DateReference.Parse("oe.ng1 + 1bd").Index);Assert.Null(DateReference.Parse("oe.ng1").BusinessDays);
        foreach(var text in new[]{"oe.ng1+0bd","oe.ng1+10001bd","oe.ng1[100000]","oe.ng1 + 1","oe.ng1 + 1bd junk","today","oe.ng1[-1]"}) Rejects.Code("date_expression",()=>DateReference.Parse(text));
    }
}
