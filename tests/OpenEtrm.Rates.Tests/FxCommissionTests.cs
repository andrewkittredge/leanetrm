using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class FxCommissionTests
{
    private readonly ReferenceRevision refs = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly CommissionPnlPoint first;
    private readonly CommissionPnlPoint last;
    private readonly FxReportingMarket market;
    private readonly CommissionPnlReport native;

    public FxCommissionTests()
    {
        var at = DateTimeOffset.Parse("2031-01-01T16:00:00Z"); var end = at.AddDays(2); var known = end.AddDays(1);
        var owner = new AccountingPositionKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var charge = new CommissionPnlFact(Guid.NewGuid(), owner.TradeId, owner.BookId, 1, ExecutionCommission.Execution, at, at,
            ExactMoney.Parse("-100", C("eur")), null, owner.BindingId);
        var payment = new AccountingFlow(Guid.NewGuid(), 1, owner, at.AddDays(1), at.AddDays(1), ExactMoney.Parse("-40", C("eur")), AccountingFlowKind.Commission);
        CommissionPnlPoint Point(DateTimeOffset time, DateTimeOffset cutoff) => new(Guid.NewGuid(), Guid.NewGuid(), time, cutoff, [charge], [payment],
            [new(owner.TradeId, owner.BookId, 1, new(ExecutionCommission.Execution, ExecutionCommission.Determined, null, C("eur")))]);
        first = Point(at, known); last = Point(end, known.AddDays(1));
        var rates = FxCommissionPnl.Queries(first, last).Distinct().Select(q => KeyValuePair.Create(q,
            FxPnlFixture.Rate(q.Currency, C("usd"), q.At, q.KnownAt, q.At == at ? "1.1" : q.At == end ? "1.2" : "1.15")));
        market = new FxReportingMarket(C("usd"), FxReportingNumerics.Policy, rates);
        native = CommissionPnl.Compare(first, last, CommissionPnl.Policy);
    }

    private ReferenceKey C(string code) => new(refs, code);

    [Fact(DisplayName = "translated fee bridge: independent cash fixing and unpaid remeasurement")]
    public void TranslatesCashAtItsFixingAndRemeasuresTheUnpaidBalance()
    {
        var row = Assert.Single(FxCommissionPnl.Compare(native, market).Rows).Values!;
        ExactMoneyAssert.Equal("-110", row.OpeningUnpaid);
        ExactMoneyAssert.Equal("-46", row.PeriodPayments);
        ExactMoneyAssert.Equal("-72", row.ClosingUnpaid);
        ExactMoneyAssert.Equal("-8", row.FxRemeasurement);
        ExactMoneyAssert.Equal("0", row.PriorKnowledgeAdjustment);
        ExactMoneyAssert.Equal("-46", row.ClosingPaid);
    }

    [Fact(DisplayName = "translated fee bridge: restated knowledge adds no prior-knowledge adjustment")]
    public void RestatedKnowledgeAddsNoPriorKnowledgeAdjustment()
    {
        var restated = Assert.Single(FxCommissionPnl.Compare(CommissionPnl.Compare(first with { KnownAt = last.KnownAt }, last, CommissionPnl.Policy), market).Rows).Values!;
        ExactMoneyAssert.Equal("0", restated.PriorKnowledgeAdjustment);
    }

    [Fact(DisplayName = "translated fee bridge: native preservation on missing FX")]
    public void MissingFxKeepsTheNativeBridgeAndReportsTheGap()
    {
        var missing = Assert.Single(FxCommissionPnl.Compare(native, new(C("usd"), FxReportingNumerics.Policy, [])).Rows);
        Assert.Null(missing.Values);
        Assert.Equal("fx_rate_missing", missing.ErrorCode);
        ExactMoneyAssert.Equal("-60", Assert.Single(native.Rows).ClosingUnpaid);
    }
}
