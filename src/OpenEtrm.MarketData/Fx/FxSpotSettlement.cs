using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.MarketData.Fx;

// Pair definitions select which calendar counts lag days and which also must be
// open on the final date. This does not infer trade dates or move contractual cash.
public sealed class FxSpotSettlement
{
    public const string Policy="fx_local_days_usd_value_date_v1";
    public int BusinessDayLag{get;}
    public CalendarDefinition CountingCalendar{get;}
    public CalendarDefinition ValueCalendar{get;}
    public FxSpotSettlement(int businessDayLag,CalendarDefinition countingCalendar,CalendarDefinition valueCalendar,string policy)
    {
        if(policy!=Policy||businessDayLag is not (1 or 2)||countingCalendar is null||valueCalendar is null)
            throw new MarketDataException("fx_settlement_policy","Select the exact pair's one- or two-day lag and both captured settlement calendars.");
        BusinessDayLag=businessDayLag;CountingCalendar=countingCalendar;ValueCalendar=valueCalendar;
    }
    public DateOnly ValueDate(DateOnly tradeDate)
    {
        CountingCalendar.RequireCoverage(tradeDate,tradeDate.AddDays(1));
        ValueCalendar.RequireCoverage(tradeDate,tradeDate.AddDays(1));
        if(CountingCalendar.Adjust(tradeDate,DateRoll.Following)!=tradeDate)
            throw new MarketDataException("fx_trade_date","The source trade date must be eligible under its selected counting calendar.");
        var date=CountingCalendar.Advance(tradeDate,BusinessDayLag);
        while(true)
        {
            ValueCalendar.RequireCoverage(date,date.AddDays(1));
            if(ValueCalendar.Adjust(date,DateRoll.Following)==date)return date;
            date=CountingCalendar.Advance(date,1);
        }
    }
}
