using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;

internal static class FxFixingScheduleChecks
{
    internal static void Run()
    {
        var revision=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string code)=>new(revision,code);
        var calendar=new CalendarDefinition(R("synthetic_fx_publication"),new(2026,11,1),new(2026,12,1),96,[],CalendarDefinition.Implementation);
        var clock=PowerClock.Capture(TimeZoneInfo.Utc);
        var profile=new FxFixingSchedule(R("synthetic_1605"),calendar,clock,new(16,0),new(16,5),FxFixingSchedule.FinalMid,FxFixingSchedule.FrozenCarry);
        var sunday=DateTimeOffset.Parse("2026-11-22T12:00:00Z");var friday=DateTimeOffset.Parse("2026-11-20T16:00:00Z");
        if(profile.Expected(sunday)!=new FxScheduledRelease(friday,friday.AddMinutes(5)))throw new Exception("A Sunday payment must expect Friday's scheduled complete bundle.");
        var endsSunday=new CalendarDefinition(R("bounded_publication"),new(2026,11,1),new(2026,11,23),96,[],CalendarDefinition.Implementation);
        var bounded=new FxFixingSchedule(R("bounded_1605"),endsSunday,clock,new(16,0),new(16,5),FxFixingSchedule.FinalMid,FxFixingSchedule.FrozenCarry);
        if(bounded.Expected(sunday).Anchor!=friday)throw new Exception("Covered Sunday conversion must not need next Monday's publication calendar.");
        var monday=DateTimeOffset.Parse("2026-11-23T16:05:00Z");
        if(profile.Expected(monday.AddTicks(-10)).Anchor!=friday||profile.Expected(monday).Anchor!=monday.AddMinutes(-5))
            throw new Exception("Release boundaries must select the latest due schedule occurrence, not the latest observation available.");
        profile.RequireAge(friday,friday.AddHours(168));
        Reject("fx_carry_age",()=>profile.RequireAge(friday,friday.AddHours(168).AddTicks(10)));
        Reject("calendar_coverage",()=>profile.Expected(DateTimeOffset.Parse("2026-12-01T12:00:00Z")));
        Reject("fx_fixing_policy",()=>new FxFixingSchedule(R("synthetic_1605"),calendar,clock,new(16,0),new(16,5),"latest",FxFixingSchedule.FrozenCarry));
        Console.WriteLine("PASS FX release selection: scheduled weekend carry, exact release boundary, calendar coverage and 168-hour age ceiling.");
    }
    private static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Expected "+code);}
}
