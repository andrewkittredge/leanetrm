using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

// Projections of immutable native determinations, never a second commission ledger.
// All known facts/payments are retained, including those effective after the valuation instant.
public sealed record CommissionPnlFact(Guid Id,Guid TradeId,Guid BookId,int Revision,string Kind,DateTimeOffset EffectiveAt,
    DateTimeOffset KnownAt,ExactMoney Amount,Guid? Reverses,Guid? BindingId);
public sealed record CommissionPnlAssessment(Guid TradeId,Guid BookId,int Revision,CommissionKindState State);
public sealed record CommissionPnlPoint(Guid ContextId,Guid SnapshotId,DateTimeOffset At,DateTimeOffset KnownAt,
    ImmutableArray<CommissionPnlFact> Facts,ImmutableArray<AccountingFlow> Payments,ImmutableArray<CommissionPnlAssessment> Assessments);
public sealed record CommissionPnlRow(Guid BookId,ReferenceKey Currency,ExactMoney OpeningUnpaid,ExactMoney RestatedOpeningUnpaid,
    ExactMoney PriorKnowledgeAdjustment,ExactMoney PeriodDeterminations,ExactMoney PeriodReversals,ExactMoney PeriodPayments,
    ExactMoney ClosingUnpaid,ExactMoney OpeningPaid,ExactMoney RestatedOpeningPaid,ExactMoney ClosingPaid);
public sealed record CommissionPnlReport(string Policy,CommissionPnlPoint Opening,CommissionPnlPoint Closing,ImmutableArray<CommissionPnlRow> Rows)
{
    public bool OpeningComplete=>Opening.Assessments.All(a=>a.State.Status==ExecutionCommission.Determined);
    public bool ClosingComplete=>Closing.Assessments.All(a=>a.State.Status==ExecutionCommission.Determined);
}

public static class CommissionPnl
{
    public const string Policy="commission_unpaid_paid_knowledge_bridge_v1";
    public static CommissionPnlReport Compare(CommissionPnlPoint opening,CommissionPnlPoint closing,string policy)
    {
        if(policy!=Policy)throw Error("commission_pnl_policy","Select the explicit commission unpaid/paid reconciliation policy.");
        Require(opening);Require(closing);
        // Reuse native payment revision rules, including corrections that move the recognition date.
        _=TradingPnlAccounting.Compare(Cash(opening),Cash(closing),TradingPnlAccounting.Version1);
        var previous=opening.Facts.ToDictionary(f=>f.Id);var current=closing.Facts.ToDictionary(f=>f.Id);
        if(previous.Any(p=>!current.TryGetValue(p.Key,out var fact)||fact!=p.Value)||
            current.Values.Any(f=>!previous.ContainsKey(f.Id)&&f.KnownAt<=opening.KnownAt))
            throw Error("commission_pnl_revision","Known determinations are immutable and cannot disappear; corrections require separate later-known native facts.");
        var keys=opening.Facts.Concat(closing.Facts).Select(f=>(f.BookId,f.Amount.Currency)).Distinct()
            .OrderBy(k=>k.BookId).ThenBy(k=>k.Currency.Revision.CatalogId).ThenBy(k=>k.Currency.Revision.RevisionId).ThenBy(k=>k.Currency.Code,StringComparer.Ordinal);
        var oldFacts=opening.Facts.ToLookup(f=>(f.BookId,f.Amount.Currency));var newFacts=closing.Facts.ToLookup(f=>(f.BookId,f.Amount.Currency));
        var oldCash=opening.Payments.ToLookup(f=>(f.Position.BookId,f.Amount.Currency));var newCash=closing.Payments.ToLookup(f=>(f.Position.BookId,f.Amount.Currency));
        var rows=ImmutableArray.CreateBuilder<CommissionPnlRow>();
        foreach(var key in keys)
        {
            var zero=ExactMoney.Parse("0",key.Currency);
            ExactMoney Sum(IEnumerable<ExactMoney> amounts)=>amounts.Aggregate(zero,(a,b)=>a.Add(b));
            var oldPaid=Sum(oldCash[key].Where(f=>f.EffectiveAt<=opening.At).Select(f=>f.Amount));
            var restatedPaid=Sum(newCash[key].Where(f=>f.EffectiveAt<=opening.At).Select(f=>f.Amount));
            var nowPaid=Sum(newCash[key].Where(f=>f.EffectiveAt<=closing.At).Select(f=>f.Amount));
            var oldUnpaid=Sum(oldFacts[key].Where(f=>f.EffectiveAt<=opening.At).Select(f=>f.Amount)).Subtract(oldPaid);
            var restatedUnpaid=Sum(newFacts[key].Where(f=>f.EffectiveAt<=opening.At).Select(f=>f.Amount)).Subtract(restatedPaid);
            var nowUnpaid=Sum(newFacts[key].Where(f=>f.EffectiveAt<=closing.At).Select(f=>f.Amount)).Subtract(nowPaid);
            var interval=newFacts[key].Where(f=>f.EffectiveAt>opening.At&&f.EffectiveAt<=closing.At).ToArray();
            rows.Add(new(key.BookId,key.Currency,oldUnpaid,restatedUnpaid,restatedUnpaid.Subtract(oldUnpaid),
                Sum(interval.Where(f=>f.Reverses is null).Select(f=>f.Amount)),Sum(interval.Where(f=>f.Reverses is not null).Select(f=>f.Amount)),
                nowPaid.Subtract(restatedPaid),nowUnpaid,oldPaid,restatedPaid,nowPaid));
        }
        return new(policy,opening,closing,rows.ToImmutable());
    }
    private static PnlAccountingPoint Cash(CommissionPnlPoint point)=>new(point.ContextId,point.SnapshotId,point.At,point.KnownAt,[],point.Payments,PnlAccountingCoverage.Complete);
    private static void Require(CommissionPnlPoint point)
    {
        if(point is null||point.Facts.IsDefault||point.Payments.IsDefault||point.Assessments.IsDefault||
            point.Facts.Select(f=>f.Id).Distinct().Count()!=point.Facts.Length||
            point.Facts.Any(f=>f.Id==Guid.Empty||f.TradeId==Guid.Empty||f.BookId==Guid.Empty||f.Revision<=0||
                f.Kind is not (ExecutionCommission.Execution or ExecutionCommission.Clearing)||f.Amount is null||
                !TradingInstant.IsSupported(f.EffectiveAt)||!TradingInstant.IsSupported(f.KnownAt)||f.KnownAt>point.KnownAt||
                (f.Amount.Numerator!="0")!=(f.BindingId is not null)||f.BindingId==Guid.Empty))
            throw Error("commission_pnl_fact","Retain each known native fee fact once with its exact owner, currency, signed amount and instants.");
        var facts=point.Facts.ToDictionary(f=>f.Id);
        if(point.Facts.Where(f=>f.Reverses is not null).GroupBy(f=>f.Reverses).Any(g=>g.Count()!=1))
            throw Error("commission_pnl_revision","A determined fee may be reversed once.");
        foreach(var reversal in point.Facts.Where(f=>f.Reverses is not null))
            if(!facts.TryGetValue(reversal.Reverses!.Value,out var original)||original.Reverses is not null||
                (reversal.TradeId,reversal.BookId,reversal.Kind,reversal.Amount.Currency)!=(original.TradeId,original.BookId,original.Kind,original.Amount.Currency)||
                reversal.Amount.Add(original.Amount).Numerator!="0"||reversal.KnownAt<original.KnownAt||reversal.EffectiveAt<original.EffectiveAt)
                throw Error("commission_pnl_revision","A reversal retains its original fee, book, currency and opposite signed amount.");
        var bindings=point.Facts.Where(f=>f.BindingId is not null).ToLookup(f=>new AccountingPositionKey(f.TradeId,f.BindingId!.Value,f.BookId));
        if(point.Payments.Any(p=>p.Kind!=AccountingFlowKind.Commission||bindings[p.Position].Count()!=1||bindings[p.Position].Single().Amount.Currency!=p.Amount.Currency))
            throw Error("commission_pnl_payment","Every fee payment retains the exact native determination's cash binding, book and currency.");
        if(point.Assessments.Any(a=>a.TradeId==Guid.Empty||a.BookId==Guid.Empty||a.Revision<=0)||
            point.Assessments.GroupBy(a=>(a.TradeId,a.State.Kind)).Any(g=>g.Count()!=1))
            throw Error("commission_pnl_assessment","Retain each applicable head-revision commission assessment once.");
        foreach(var trade in point.Assessments.GroupBy(a=>a.TradeId))_=ExecutionCommission.Line(trade.Select(a=>a.State),[]);
    }
    private static MarketDataException Error(string code,string message)=>new(code,message);
}
