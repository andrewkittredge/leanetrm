using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

internal static class CommissionPnlChecks
{
    internal static void Run()
    {
        var reference=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        var at=DateTimeOffset.Parse("2026-11-20T16:00:00Z");var end=at.AddDays(3);var early=end.AddDays(1);var late=early.AddDays(1);
        foreach(var code in new[]{"usd","eur","gbp","cad"})
        {
            var currency=new ReferenceKey(reference,code);var trade=Guid.NewGuid();var book=Guid.NewGuid();var binding=Guid.NewGuid();
            ExactMoney M(string amount)=>ExactMoney.Parse(amount,currency);
            var fee=new CommissionPnlFact(Guid.NewGuid(),trade,book,1,ExecutionCommission.Execution,at.AddDays(-1),early.AddHours(-1),M("-10"),null,binding);
            var paid=new AccountingFlow(Guid.NewGuid(),1,new(trade,binding,book),at.AddHours(-1),early.AddHours(-1),M("-3"),AccountingFlowKind.Commission);
            var reversal=fee with{Id=Guid.NewGuid(),Revision=2,EffectiveAt=end,KnownAt=late,Amount=M("10"),Reverses=fee.Id,BindingId=Guid.NewGuid()};
            var replacement=fee with{Id=Guid.NewGuid(),Revision=2,EffectiveAt=end,KnownAt=late,Amount=M("-12"),BindingId=Guid.NewGuid()};
            CommissionPnlPoint Point(DateTimeOffset time,DateTimeOffset knowledge,ImmutableArray<CommissionPnlFact> facts,ImmutableArray<AccountingFlow> payments)=>
                new(Guid.NewGuid(),Guid.NewGuid(),time,knowledge,facts,payments,[new(trade,book,time==at?1:2,new(ExecutionCommission.Execution,ExecutionCommission.Determined,null,currency))]);
            var open=Point(at,early,[fee],[paid]);var close=Point(end,late,[fee,reversal,replacement],[paid]);
            var result=CommissionPnl.Compare(open,close,CommissionPnl.Policy);var row=result.Rows.Single();
            Equal(row.OpeningUnpaid,"-7");Equal(row.ClosingUnpaid,"-9");Equal(row.PeriodDeterminations,"-12");Equal(row.PeriodReversals,"10");
            Equal(row.OpeningPaid,"-3");Equal(row.ClosingPaid,"-3");Equal(row.PriorKnowledgeAdjustment,"0");
            // Later knowledge corrects a pre-opening payment. The native fee is unchanged.
            var correction=paid with{Revision=2,KnownAt=late,Amount=M("-4")};
            var corrected=CommissionPnl.Compare(open,close with{Payments=[correction]},CommissionPnl.Policy).Rows.Single();
            Equal(corrected.PriorKnowledgeAdjustment,"1");Equal(corrected.RestatedOpeningUnpaid,"-6");Equal(corrected.ClosingUnpaid,"-8");
            var restated=CommissionPnl.Compare(Point(at,late,[fee,reversal,replacement],[correction]),close with{Payments=[correction]},CommissionPnl.Policy).Rows.Single();
            Equal(restated.PriorKnowledgeAdjustment,"0");Equal(restated.ClosingUnpaid,"-8");
            var balancePaid=paid with{AllocationId=Guid.NewGuid(),EffectiveAt=end,KnownAt=late,Amount=M("-7")};
            var paidOld=CommissionPnl.Compare(open,close with{Payments=[paid,balancePaid]},CommissionPnl.Policy).Rows.Single();
            Equal(paidOld.PeriodPayments,"-7");Equal(paidOld.ClosingUnpaid,"-2");
            // A reversal is a receivable even after the old obligation has been paid.
            var refund=balancePaid with{AllocationId=Guid.NewGuid(),Position=new(trade,reversal.BindingId!.Value,book),Amount=M("10")};
            var replacementPaid=balancePaid with{AllocationId=Guid.NewGuid(),Position=new(trade,replacement.BindingId!.Value,book),Amount=M("-12")};
            Equal(CommissionPnl.Compare(open,close with{Payments=[paid,balancePaid,refund,replacementPaid]},CommissionPnl.Policy).Rows.Single().ClosingUnpaid,"0");
            var unknown=close with{Assessments=[new(trade,book,2,new(ExecutionCommission.Execution,ExecutionCommission.UnassessedStatus,ExecutionCommission.NoScheduleRow,null))]};
            if(CommissionPnl.Compare(open,unknown,CommissionPnl.Policy).ClosingComplete)throw new Exception("An unassessed fee became a determined zero.");
            var zero=fee with{Amount=M("0"),BindingId=null};
            var zeroResult=CommissionPnl.Compare(Point(at,early,[zero],[]),Point(end,late,[zero],[]),CommissionPnl.Policy);
            if(!zeroResult.ClosingComplete)throw new Exception("A determined zero is incomplete.");
            Equal(zeroResult.Rows.Single().ClosingUnpaid,"0");
            Refused(()=>CommissionPnl.Compare(open with{Payments=[]},close with{Facts=[replacement],Payments=[]},CommissionPnl.Policy),"commission_pnl_revision");
            Refused(()=>CommissionPnl.Compare(open,close with{Facts=[fee with{Amount=M("-11")},reversal,replacement]},CommissionPnl.Policy),"commission_pnl_revision");
            Refused(()=>CommissionPnl.Compare(open,close with{Payments=[paid with{Position=new(trade,Guid.NewGuid(),book)}]},CommissionPnl.Policy),"commission_pnl_payment");
        }
        Console.WriteLine("PASS commission P&L across USD/EUR/GBP/CAD: unpaid/paid, amendments, refund, late correction, both knowledge views, determined zero and unassessed fees.");
    }
    static void Equal(ExactMoney actual,string expected)
    {if(actual.ToExactString()!=expected)throw new Exception($"Commission bridge expected {expected}, got {actual.ToExactString()}.");}
    static void Refused(Action action,string code)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception($"Expected {code}.");}
}
