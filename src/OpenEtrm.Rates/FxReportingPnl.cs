using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Rates;

public enum FxPnlValueBasis { CurrentPresentValue=1,Unsupported }
public sealed record FxPnlPoint(PnlAccountingPoint Accounting,ImmutableDictionary<AccountingPositionKey,FxPnlValueBasis> ValueBases);
public sealed record FxPnlAmounts(ExactMoney OpeningValue,ExactMoney ClosingValue,ExactMoney ValueMovement,ExactMoney PeriodCash,
    ExactMoney PriorCashKnowledgeAdjustment,ExactMoney NonEarningTransfers,ExactMoney EconomicPnl);
public sealed record FxCommissionPayments(ExactMoney? Amount,string? ErrorCode,string? Detail);
public sealed record FxPnlPosition(PnlAccountingPosition Native,FxPnlAmounts? Values,string? ErrorCode,string? Detail,FxCommissionPayments Commissions);
public sealed record FxPnlReport(PnlAccountingReport Native,ReferenceKey Currency,string NumericalPolicy,
    ImmutableArray<FxPnlPosition> Positions,FxPnlAmounts? Total,string? TotalError,FxCommissionPayments Commissions,FxReportingMarket Market);

public static class FxReportingPnl
{
    public static FxPnlReport Compare(FxPnlPoint opening,FxPnlPoint closing,FxReportingMarket market)
    {
        if(opening?.ValueBases is null||closing?.ValueBases is null||market is null)
            throw new MarketDataException("fx_pnl_context","Supply both native accounting points, declared value bases and the prepared reporting market.");
        // Validate native completeness and allocation revisions before converting.
        // Translated amounts never masquerade as revisions in the native ledger.
        var native=TradingPnlAccounting.Compare(opening.Accounting,closing.Accounting,TradingPnlAccounting.Version1);
        var first=new Endpoint(opening);var last=new Endpoint(closing);
        foreach(var point in new[]{first,last})
            if(point.Point.ValueBases.Keys.Any(k=>!point.Positions.ContainsKey(k))||point.Point.ValueBases.Values.Any(v=>!Enum.IsDefined(v)))
                throw new MarketDataException("fx_pnl_context","Value-basis declarations must belong to exact native endpoint holdings.");
        var rows=ImmutableArray.CreateBuilder<FxPnlPosition>();
        // Keep original converted leaves for final aggregation; a row subtotal
        // cannot discard the absolute-leaf numerical admission budget.
        var totals=new Leaves();var allCommissions=new List<ExactMoney>();
        foreach(var row in native.Positions)
        {
            var commissions=new List<ExactMoney>();FxCommissionPayments fee;
            try
            {
                Cash(first,true,AccountingFlowKind.Commission,(_,amount,_)=>commissions.Add(amount));
                Cash(last,false,AccountingFlowKind.Commission,(_,amount,_)=>commissions.Add(amount));
                fee=new(FxReportingNumerics.Sum(commissions,market.Currency,market.NumericalPolicy),null,null);
                allCommissions.AddRange(commissions);
            }
            catch(MarketDataException error)when(Unavailable(error)){fee=new(null,error.Code,error.Message);}
            void Cash(Endpoint point,bool prior,AccountingFlowKind? kind,Action<AccountingFlow,ExactMoney,bool> accept)
            {
                foreach(var flow in point.Flows[row.Position].Where(f=>kind is null?f.Kind!=AccountingFlowKind.Commission:f.Kind==kind))
                {
                    var amount=market.Convert(flow.Amount,flow.EffectiveAt,point.Point.Accounting.KnownAt,
                        flow.Kind==AccountingFlowKind.NonEarningTransfer?FxPnlRateUse.Transfer:FxPnlRateUse.Cash);
                    accept(flow,prior?amount.Scale(ExactDecimal.Parse("-1")):amount,prior);
                }
            }
            try
            {
                var leaves=new Leaves();
                ExactMoney Value(Endpoint endpoint)
                {
                    if(!endpoint.Positions.TryGetValue(row.Position,out var held))return ExactMoney.Parse("0",market.Currency);
                    var point=endpoint.Point;
                    if(!point.ValueBases.TryGetValue(row.Position,out var basis)||basis!=FxPnlValueBasis.CurrentPresentValue)
                        throw new MarketDataException("fx_value_basis","The native endpoint value has no qualified current-PV conversion contract.");
                    return market.Convert(held.RemainingValue,point.Accounting.At,point.Accounting.KnownAt,FxPnlRateUse.Endpoint);
                }
                leaves.Opening.Add(Value(first));leaves.Closing.Add(Value(last));
                void Recognize(AccountingFlow flow,ExactMoney amount,bool prior)
                {
                    if(flow.Kind==AccountingFlowKind.NonEarningTransfer)leaves.Transfers.Add(amount);
                    else if(prior||flow.EffectiveAt<=opening.Accounting.At)leaves.PriorCash.Add(amount);
                    else leaves.PeriodCash.Add(amount);
                }
                Cash(first,true,null,Recognize);Cash(last,false,null,Recognize);
                var values=leaves.Sum(market);
                if(row.Incomplete)rows.Add(new(row,null,"pnl_incomplete_valuation","The native remaining-value estimate is incomplete.",fee));
                else{rows.Add(new(row,values,null,null,fee));totals.Add(leaves);}
            }
            catch(MarketDataException error)when(Unavailable(error))
            {rows.Add(new(row,null,error.Code,error.Message,fee));}
        }
        FxPnlAmounts? total=null;string? totalError=null;
        if(rows.Any(r=>r.Values is null))totalError="fx_pnl_incomplete";
        else
        {
            try{total=totals.Sum(market);}
            catch(MarketDataException error)when(error.Code=="fx_numeric_range"){totalError=error.Code;}
        }
        FxCommissionPayments fees;
        if(rows.Any(r=>r.Commissions.Amount is null))fees=new(null,"fx_fees_incomplete","One or more commission payment translations are unavailable.");
        else
        {
            try{fees=new(FxReportingNumerics.Sum(allCommissions,market.Currency,market.NumericalPolicy),null,null);}
            catch(MarketDataException error)when(Unavailable(error)){fees=new(null,error.Code,error.Message);}
        }
        return new(native,market.Currency,market.NumericalPolicy,rows.ToImmutable(),total,totalError,fees,market);
    }
    private static bool Unavailable(MarketDataException error)=>error.Code is "fx_rate_missing" or "fx_value_basis" or "fx_numeric_range";
    private sealed class Endpoint(FxPnlPoint point)
    {
        internal readonly FxPnlPoint Point=point;
        internal readonly Dictionary<AccountingPositionKey,PnlPositionValue> Positions=point.Accounting.Positions.ToDictionary(p=>p.Position);
        internal readonly ILookup<AccountingPositionKey,AccountingFlow> Flows=point.Accounting.Flows.Where(f=>f.EffectiveAt<=point.Accounting.At).ToLookup(f=>f.Position);
    }
    private sealed class Leaves
    {
        internal readonly List<ExactMoney> Opening=[],Closing=[],PeriodCash=[],PriorCash=[],Transfers=[];
        internal void Add(Leaves other)
        {Opening.AddRange(other.Opening);Closing.AddRange(other.Closing);PeriodCash.AddRange(other.PeriodCash);PriorCash.AddRange(other.PriorCash);Transfers.AddRange(other.Transfers);}
        internal FxPnlAmounts Sum(FxReportingMarket market)
        {
            ExactMoney Sum(IEnumerable<ExactMoney> values)=>FxReportingNumerics.Sum(values,market.Currency,market.NumericalPolicy);
            IEnumerable<ExactMoney> Negative(IEnumerable<ExactMoney> values)=>values.Select(v=>v.Scale(ExactDecimal.Parse("-1")));
            var movement=Closing.Concat(Negative(Opening)).ToArray();
            return new(Sum(Opening),Sum(Closing),Sum(movement),Sum(PeriodCash),Sum(PriorCash),Sum(Transfers),
                Sum(movement.Concat(PeriodCash).Concat(PriorCash).Concat(Negative(Transfers))));
        }
    }
}
