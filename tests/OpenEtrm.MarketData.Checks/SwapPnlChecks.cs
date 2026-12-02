using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

internal static class SwapPnlChecks
{
    internal static void Run()
    {
        var currency=new ReferenceKey(new(Guid.NewGuid(),Guid.NewGuid()),"eur");
        var owner=new AccountingPositionKey(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var at=DateTimeOffset.Parse("2026-10-13T16:00:00Z");var later=at.AddDays(3);var known=later.AddDays(1);
        var context=Guid.NewGuid();var payment=Guid.NewGuid();var contribution=Guid.NewGuid();
        var allocation=new SwapAccountingAllocation(payment,contribution,owner,later,known,7,ExactMoney.Parse("60",currency));
        var ledger=SwapAccountingAllocation.Flows([allocation],known);
        if(ledger.Single().AllocationId==payment||ledger.Single().Revision!=7||ledger.Single().EffectiveAt!=later)
            throw new Exception("Swap P&L lost its exact allocation identity or cash instant.");
        var other=allocation with{ContributionId=Guid.NewGuid(),Amount=ExactMoney.Parse("-60",currency)};
        var net=SwapAccountingAllocation.Flows([allocation,other],known);
        if(net.Length!=2||net[0].AllocationId==net[1].AllocationId)throw new Exception("Zero-net payment discarded monetary leaves.");
        var currentOwner=owner with{BindingId=Guid.NewGuid()};
        if(SwapAccountingAllocation.Flows([allocation],known).Single().Position!=owner)
            throw new Exception("Amendment rebound an original payment's owner.");
        PnlAccountingPoint Point(DateTimeOffset time,string value)=>new(context,Guid.NewGuid(),time,known,[new(owner,ExactMoney.Parse(value,currency))],ledger,PnlAccountingCoverage.Complete);
        var report=TradingPnlAccounting.Compare(Point(at,"100"),Point(later,"40"),TradingPnlAccounting.Version1);
        if(report.Positions.Single().EconomicPnl.ToExactString()!="0"||report.Positions.Single().PeriodCash.ToExactString()!="60")
            throw new Exception("A known future-effective swap payment was lost or recognized before its cash instant.");
        Console.WriteLine("PASS swap P&L retains native payment identity and reconciles settlement cash with remaining value.");
    }
}
