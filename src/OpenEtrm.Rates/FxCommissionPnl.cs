using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Rates;

public sealed record FxCommissionAmounts(ExactMoney OpeningUnpaid,ExactMoney RestatedOpeningUnpaid,ExactMoney PriorKnowledgeAdjustment,
    ExactMoney PeriodDeterminations,ExactMoney PeriodReversals,ExactMoney PeriodPayments,ExactMoney FxRemeasurement,
    ExactMoney ClosingUnpaid,ExactMoney OpeningPaid,ExactMoney RestatedOpeningPaid,ExactMoney ClosingPaid);
public sealed record FxCommissionRow(CommissionPnlRow Native,FxCommissionAmounts? Values,string? ErrorCode,string? Detail);
public sealed record FxCommissionReport(string Policy,ReferenceKey Currency,bool OpeningComplete,bool ClosingComplete,ImmutableArray<FxCommissionRow> Rows);

public static class FxCommissionPnl
{
    public const string Policy="fx_commission_unpaid_paid_bridge_v1";
    public static IEnumerable<FxPnlRateQuery> Queries(CommissionPnlPoint opening,CommissionPnlPoint closing)
    {
        foreach(var (point,at) in new[]{(opening,opening.At),(closing,opening.At),(closing,closing.At)})
        {
            foreach(var fact in point.Facts.Where(f=>f.EffectiveAt<=at))
            {
                yield return new(fact.Amount.Currency,at,point.KnownAt,FxPnlRateUse.Endpoint);
                yield return new(fact.Amount.Currency,fact.EffectiveAt,point.KnownAt,FxPnlRateUse.Cash);
            }
            foreach(var payment in point.Payments.Where(p=>p.EffectiveAt<=at))
            {
                yield return new(payment.Amount.Currency,at,point.KnownAt,FxPnlRateUse.Endpoint);
                yield return new(payment.Amount.Currency,payment.EffectiveAt,point.KnownAt,FxPnlRateUse.Cash);
            }
        }
    }
    public static FxCommissionReport Compare(CommissionPnlReport native,FxReportingMarket market)
    {
        // Validate actual histories independently of the translated values.
        _=CommissionPnl.Compare(native.Opening,native.Closing,native.Policy);
        var rows=ImmutableArray.CreateBuilder<FxCommissionRow>();
        var opening=native.Opening;var closing=native.Closing;
        var oldFacts=opening.Facts.ToLookup(f=>(f.BookId,f.Amount.Currency));var newFacts=closing.Facts.ToLookup(f=>(f.BookId,f.Amount.Currency));
        var oldCash=opening.Payments.ToLookup(f=>(f.Position.BookId,f.Amount.Currency));var newCash=closing.Payments.ToLookup(f=>(f.Position.BookId,f.Amount.Currency));
        foreach(var row in native.Rows)
        {
            var key=(row.BookId,row.Currency);
            try
            {
                ExactMoney Sum(IEnumerable<ExactMoney> amounts)=>FxReportingNumerics.Sum(amounts,market.Currency,market.NumericalPolicy);
                static IEnumerable<ExactMoney> Negative(IEnumerable<ExactMoney> amounts)=>amounts.Select(a=>a.Scale(ExactDecimal.Parse("-1")));
                ExactMoney[] Paid(IEnumerable<AccountingFlow> flows,DateTimeOffset at,DateTimeOffset known)=>[..flows.Where(f=>f.EffectiveAt<=at)
                    .Select(f=>market.Convert(f.Amount,f.EffectiveAt,known,FxPnlRateUse.Cash))];
                ExactMoney[] Unpaid(IEnumerable<CommissionPnlFact> facts,IEnumerable<AccountingFlow> payments,DateTimeOffset at,DateTimeOffset known)=>
                    [..facts.Where(f=>f.EffectiveAt<=at).Select(f=>market.Convert(f.Amount,at,known,FxPnlRateUse.Endpoint)),
                        ..payments.Where(p=>p.EffectiveAt<=at).Select(p=>market.Convert(p.Amount,at,known,FxPnlRateUse.Endpoint).Scale(ExactDecimal.Parse("-1")))];
                var first=Unpaid(oldFacts[key],oldCash[key],opening.At,opening.KnownAt);
                var restated=Unpaid(newFacts[key],newCash[key],opening.At,closing.KnownAt);
                var last=Unpaid(newFacts[key],newCash[key],closing.At,closing.KnownAt);
                ExactMoney[] Determinations(bool reversal)=>[..newFacts[key].Where(f=>f.EffectiveAt>opening.At&&f.EffectiveAt<=closing.At&&(f.Reverses is not null)==reversal)
                    .Select(f=>market.Convert(f.Amount,f.EffectiveAt,closing.KnownAt,FxPnlRateUse.Cash))];
                var charges=Determinations(false);var reversals=Determinations(true);
                var payments=Paid(newCash[key].Where(p=>p.EffectiveAt>opening.At),closing.At,closing.KnownAt);
                var movement=last.Concat(Negative(restated)).Concat(Negative(charges)).Concat(Negative(reversals)).Concat(payments);
                rows.Add(new(row,new(Sum(first),Sum(restated),Sum(restated.Concat(Negative(first))),Sum(charges),Sum(reversals),Sum(payments),
                    Sum(movement),Sum(last),Sum(Paid(oldCash[key],opening.At,opening.KnownAt)),Sum(Paid(newCash[key],opening.At,closing.KnownAt)),
                    Sum(Paid(newCash[key],closing.At,closing.KnownAt))),null,null));
            }
            catch(MarketDataException error)when(error.Code is "fx_rate_missing" or "fx_numeric_range")
            {rows.Add(new(row,null,error.Code,error.Message));}
        }
        return new(Policy,market.Currency,native.OpeningComplete,native.ClosingComplete,rows.ToImmutable());
    }
}
