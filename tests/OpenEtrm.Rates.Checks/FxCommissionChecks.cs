using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

internal static class FxCommissionChecks
{
    internal static int Run()
    {
        var refs=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());ReferenceKey C(string c)=>new(refs,c);
        var at=DateTimeOffset.Parse("2031-01-01T16:00:00Z");var end=at.AddDays(2);var known=end.AddDays(1);
        var owner=new AccountingPositionKey(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var charge=new CommissionPnlFact(Guid.NewGuid(),owner.TradeId,owner.BookId,1,ExecutionCommission.Execution,at,at,
            ExactMoney.Parse("-100",C("eur")),null,owner.BindingId);
        var payment=new AccountingFlow(Guid.NewGuid(),1,owner,at.AddDays(1),at.AddDays(1),ExactMoney.Parse("-40",C("eur")),AccountingFlowKind.Commission);
        CommissionPnlPoint Point(DateTimeOffset time,DateTimeOffset cutoff)=>new(Guid.NewGuid(),Guid.NewGuid(),time,cutoff,[charge],[payment],
            [new(owner.TradeId,owner.BookId,1,new(ExecutionCommission.Execution,ExecutionCommission.Determined,null,C("eur")))]);
        var first=Point(at,known);var last=Point(end,known.AddDays(1));
        var rates=FxCommissionPnl.Queries(first,last).Distinct().Select(q=>KeyValuePair.Create(q,
            FxPnlFixture.Rate(q.Currency,C("usd"),q.At,q.KnownAt,q.At==at?"1.1":q.At==end?"1.2":"1.15")));
        var market=new FxReportingMarket(C("usd"),FxReportingNumerics.Policy,rates);
        var native=CommissionPnl.Compare(first,last,CommissionPnl.Policy);
        var result=FxCommissionPnl.Compare(native,market);var row=result.Rows.Single().Values!;
        Equal(row.OpeningUnpaid,"-110");Equal(row.PeriodPayments,"-46");Equal(row.ClosingUnpaid,"-72");Equal(row.FxRemeasurement,"-8");
        Equal(row.PriorKnowledgeAdjustment,"0");Equal(row.ClosingPaid,"-46");
        var restated=FxCommissionPnl.Compare(CommissionPnl.Compare(first with{KnownAt=last.KnownAt},last,CommissionPnl.Policy),market).Rows.Single().Values!;
        Equal(restated.PriorKnowledgeAdjustment,"0");
        var missing=FxCommissionPnl.Compare(native,new(C("usd"),FxReportingNumerics.Policy,[]));
        if(missing.Rows.Single().Values is not null||missing.Rows.Single().ErrorCode!="fx_rate_missing")throw new Exception("Missing fee FX became zero.");
        Equal(native.Rows.Single().ClosingUnpaid,"-60");
        Console.WriteLine("PASS translated fee bridge: independent cash fixing, unpaid remeasurement, original/restated knowledge and native preservation on missing FX.");
        return 1;
    }
    private static void Equal(ExactMoney money,string expected)
    {if(money.ToExactString()!=expected)throw new Exception($"Expected {expected}, got {money.ToExactString()}.");}
}
