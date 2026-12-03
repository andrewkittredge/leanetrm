using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

// Recorded FX cash under nonzero foreign rates and a one-year forward.
public sealed class FxDatedCashTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2031-01-01T00:00:00Z");

    private readonly ReferenceRevision refs = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly AccountingPositionKey owner = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    private readonly FxForwardCurve curve;
    private readonly CurveModel model;
    private readonly TimedCashPayment payment;
    private readonly TimedCashPayment overdue;
    private readonly AccountingFlow paid;
    private DateTimeOffset known = At.AddDays(2);
    private MarketSnapshot source;

    public FxDatedCashTests()
    {
        curve = FxPnlFixture.Curve(C("usd"), C("cad"), At, known, "1.1", "0.25", "0.5625");
        source = curve.Bundle.BaseSource with { Id = Guid.NewGuid(), Selections = [.. curve.Bundle.BaseSource.Selections.Where(s => s.Observation.Role == ObservationRole.Parameter)] };
        payment = new TimedCashPayment(C("usd"), At.AddDays(365));
        overdue = new TimedCashPayment(C("usd"), At.AddDays(-1));
        paid = new AccountingFlow(Guid.NewGuid(), 1, owner, At, At, ExactMoney.Parse("100", C("usd")), AccountingFlowKind.EconomicCash);
        model = new CurveModel(source.Definitions, refs, [], [], [], [], [], [new(C("input"), NumericKind.Dimensionless, null, null, ExactDecimal.Parse("-1"), ExactDecimal.Parse("2"))],
            source.Selections.Select(s => new MarketSeries(s.Input.Series, null, null, C("input"))));
    }

    private ReferenceKey C(string code) => new(refs, code);
    private RecordedCashValuation Cash(CashPaymentInstrument instrument, ImmutableArray<AccountingFlow> flows) =>
        new(owner, instrument, new(ExactDecimal.Parse("100"), C("usd")), flows, RecordedCashValuation.Policy, source.Knowledge!.ContextId, known);
    private PnlPositionValue Native(CashPaymentInstrument instrument, RecordedCashValuation state)
    {
        var trade = new Trade(owner.TradeId, owner.BookId, [new(owner.BindingId, instrument, state.Quantity)]);
        var provider = instrument.Due(At) ? null : new InstantCurrencyDiscounting([instrument.Payment], source, curve.Bundle.BaseMapping, RateDiscountTiming.Version);
        var setup = new ValuationSetup(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, provider)
        { BindingStates = ImmutableDictionary<MeasureBinding, IBindingValuationState>.Empty.Add(new(owner.TradeId, owner.BindingId), state) };
        var portfolio = ValuationPortfolio.FromTrades([trade], setup);
        Assert.True(Assert.Single(portfolio.Declare(source)).ValueBasis == ValuationValueBasis.CurrentPresentValue,
            "Native cash must declare its current-PV conversion basis.");
        return new(owner, RiskEngine.CalculateExact(RiskEngine.Prepare(model, source, [portfolio]), [], RiskEngine.ExactNumericalPolicy)
            .Groups.Single().BaseValues.Single().Value);
    }
    private FxDatedCashValue Project(CashPaymentInstrument instrument, RecordedCashValuation state) =>
        FxDatedCash.Project(instrument, state, source, Native(instrument, state), C("cad"), curve, false, FxDatedCash.Policy, FxReportingNumerics.Policy);

    [Fact(DisplayName = "recorded FX cash: a future payment converts at its one-year forward and keeps its contractual maturity")]
    public void FuturePaymentConvertsAtItsForward()
    {
        var future = Project(payment, Cash(payment, []));
        ExactMoneyAssert.Equal("80", future.NativePresentValue);
        ExactMoneyAssert.Equal("137.382458539921354018", future.FutureNominal!);
        ExactMoneyAssert.Equal("87.924773465549666572", future.PresentValue);
        Assert.False(future.DueAt != payment.PaymentAt || future.State != "future_unpaid", "Dated cash lost its contractual maturity.");
    }

    [Fact(DisplayName = "recorded FX cash: overdue cash keeps its original due date without a backward forward")]
    public void OverdueCashKeepsItsOriginalDate()
    {
        var due = Project(overdue, Cash(overdue, []));
        ExactMoneyAssert.Equal("109.905966831937083215", due.PresentValue);
        Assert.False(due.FutureNominal is not null || due.DueAt != overdue.PaymentAt || due.State != "due_unpaid",
            "Overdue cash moved its due date or created a backward forward.");
    }

    [Fact(DisplayName = "recorded FX cash: fully paid cash is excluded and needs no FX inputs")]
    public void PaidCashIsExcluded()
    {
        var paidState = Cash(overdue, [paid]);
        var settled = FxDatedCash.Project(overdue, paidState, source, Native(overdue, paidState), C("cad"), null, false, FxDatedCash.Policy, FxReportingNumerics.Policy);
        ExactMoneyAssert.Equal("0", settled.PresentValue);
        Assert.False(settled.State != "paid" || settled.Quote is not null, "Fully paid cash demanded FX inputs or retained an unpaid balance.");
    }

    [Fact(DisplayName = "recorded FX cash: a partial payment leaves the native remaining PV to translate once")]
    public void PartialPaymentTranslatesTheNativeRemainder()
    {
        var partial = Project(payment, Cash(payment, [paid with { Amount = ExactMoney.Parse("25", C("usd")) }]));
        ExactMoneyAssert.Equal("75", partial.NativeOutstanding);
        ExactMoneyAssert.Equal("60", partial.NativePresentValue);
        // Native quantity and payments are applied once, at their owned binding.
        Assert.True(partial.PresentValue == FxReportingNumerics.Translate(ExactMoney.Parse("60", C("usd")), C("cad"), curve.At(At).Factor, FxReportingNumerics.Policy),
            "Forward PV disagreed with translating the independent native remaining PV.");
    }

    [Fact(DisplayName = "recorded FX cash: restated knowledge keeps the retained FX bundle's original input cutoff")]
    public void RestatedKnowledgeKeepsTheOriginalInputCutoff()
    {
        var originalKnowledge = known; known = known.AddDays(1); source = source.WithKnowledge(Guid.NewGuid(), known);
        var restated = Project(payment, Cash(payment, []));
        ExactMoneyAssert.Equal("87.924773465549666572", restated.PresentValue);
        Assert.True(restated.Quote!.Fixing.Snapshot.Knowledge!.KnownAt == originalKnowledge,
            "Restated cash relabelled the retained FX bundle's original input cutoff.");
    }
}
