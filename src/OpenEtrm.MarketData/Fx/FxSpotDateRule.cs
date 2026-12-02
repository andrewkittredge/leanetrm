using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.MarketData.Fx;

// The first supported source uses its local anchor date as trade date, with no
// next-day roll. Both clocks and the spot settlement time are explicitly supplied.
public sealed class FxSpotDateRule
{
    public const string Policy="fx_source_local_date_explicit_spot_time_v1";
    public PowerClock SourceClock{get;}
    public PowerClock SettlementClock{get;}
    public TimeOnly SettlementTime{get;}
    public FxSpotDateRule(PowerClock sourceClock,PowerClock settlementClock,TimeOnly settlementTime,string policy)
    {
        if(policy!=Policy||sourceClock is null||settlementClock is null)
            throw new MarketDataException("fx_settlement_policy","Select the source-local-date rule, both captured clocks and the exact spot settlement time.");
        SourceClock=sourceClock;SettlementClock=settlementClock;SettlementTime=settlementTime;
    }
    public void Require(DateTimeOffset anchor,DateOnly tradeDate,DateTimeOffset spotAt,FxSpotSettlement settlement)
    {
        if(!TradingInstant.IsSupported(anchor)||!TradingInstant.IsSupported(spotAt)||settlement is null||
            SourceClock.OperatingDate(anchor)!=tradeDate||spotAt<anchor||
            SettlementClock.AtLocal(settlement.ValueDate(tradeDate),SettlementTime).ToUniversalTime()!=spotAt)
            throw new MarketDataException("fx_settlement","Retain the source rule's exact trade date and calendar/clock-resolved spot instant.");
    }
}
