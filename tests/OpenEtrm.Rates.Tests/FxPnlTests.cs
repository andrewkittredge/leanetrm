using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

// Each behaviour holds for EUR, GBP and CAD reported in USD.
public sealed class FxPnlTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-11-20T16:00:00Z");
    private static readonly DateTimeOffset End = At.AddDays(3);
    private static readonly DateTimeOffset OldKnowledge = End.AddDays(1);
    private static readonly DateTimeOffset Later = OldKnowledge.AddDays(1);

    private readonly ReferenceRevision references = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly AccountingPositionKey owner = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private ReferenceKey R(string code) => new(references, code);
    private static ExactMoney Money(string text, ReferenceKey currency) => ExactMoney.Parse(text, currency);
    private FxPnlPoint Point(DateTimeOffset time, DateTimeOffset known, ReferenceKey currency, string value, ImmutableArray<AccountingFlow> cash) =>
        new(new(Guid.NewGuid(), Guid.NewGuid(), time, known, [new(owner, Money(value, currency))], cash, PnlAccountingCoverage.Complete),
            ImmutableDictionary<AccountingPositionKey, FxPnlValueBasis>.Empty.Add(owner, FxPnlValueBasis.CurrentPresentValue));
    // These rates are obtained from real same-anchor zero-rate bundles, not
    // translated native cash revisions or fabricated allocation identities.
    private FxReportingRate Rate(ReferenceKey currency, DateTimeOffset time, DateTimeOffset known, string mid) => FxPnlFixture.Rate(currency, R("usd"), time, known, mid);
    private FxPnlPoint Opening(ReferenceKey currency) => Point(At, OldKnowledge, currency, "100", []);
    private FxPnlPoint Closing(ReferenceKey currency) => Point(End, Later, currency, "105", []);
    private FxReportingMarket EndpointRates(ReferenceKey currency) => new(R("usd"), FxReportingNumerics.Policy,
        [new(new(currency, At, OldKnowledge, FxPnlRateUse.Endpoint), Rate(currency, At, OldKnowledge, "1.1")),
         new(new(currency, End, Later, FxPnlRateUse.Endpoint), Rate(currency, End, Later, "1.2"))]);
    private AccountingFlow Paid(ReferenceKey currency) => new(Guid.NewGuid(), 1, owner, End, Later, Money("100", currency), AccountingFlowKind.EconomicCash);
    private AccountingFlow Historical(ReferenceKey currency) => Paid(currency) with { EffectiveAt = At.AddHours(-1), KnownAt = OldKnowledge.AddHours(-1) };
    private FxReportingMarket CorrectionRates(ReferenceKey currency, AccountingFlow historical) => new(R("usd"), FxReportingNumerics.Policy,
        [new(new(currency, At, OldKnowledge, FxPnlRateUse.Endpoint), Rate(currency, At, OldKnowledge, "1.1")),
         new(new(currency, End, Later, FxPnlRateUse.Endpoint), Rate(currency, End, Later, "1.1")),
         new(new(currency, historical.EffectiveAt, OldKnowledge, FxPnlRateUse.Cash), Rate(currency, historical.EffectiveAt, OldKnowledge, "1.1")),
         new(new(currency, historical.EffectiveAt, Later, FxPnlRateUse.Cash), Rate(currency, historical.EffectiveAt, Later, "1.12"))]);

    [Theory(DisplayName = "FX P&L: joint price and FX movement is reported while native values are preserved")]
    [InlineData("eur")]
    [InlineData("gbp")]
    [InlineData("cad")]
    public void JointMovementPreservesNativeValues(string code)
    {
        var currency = R(code);
        var joint = FxReportingPnl.Compare(Opening(currency), Closing(currency), EndpointRates(currency));
        ExactMoneyAssert.Equal("16", joint.Total!.EconomicPnl);
        ExactMoneyAssert.Equal("5", Assert.Single(joint.Native.Positions).EconomicPnl);
    }

    [Theory(DisplayName = "FX P&L: a paid lifecycle conserves reporting value as period cash")]
    [InlineData("eur")]
    [InlineData("gbp")]
    [InlineData("cad")]
    public void PaidLifecycleConservesValue(string code)
    {
        var currency = R(code);
        var paidRates = new FxReportingMarket(R("usd"), FxReportingNumerics.Policy,
            [new(new(currency, At, OldKnowledge, FxPnlRateUse.Endpoint), Rate(currency, At, OldKnowledge, "1.1")),
             new(new(currency, End, Later, FxPnlRateUse.Endpoint), Rate(currency, End, Later, "1.1")),
             new(new(currency, End, Later, FxPnlRateUse.Cash), Rate(currency, End, Later, "1.1"))]);
        var settled = FxReportingPnl.Compare(Opening(currency), Point(End, Later, currency, "0", [Paid(currency)]), paidRates);
        ExactMoneyAssert.Equal("0", settled.Total!.EconomicPnl);
        ExactMoneyAssert.Equal("110", settled.Total.PeriodCash);
    }

    [Theory(DisplayName = "FX P&L: FX cash corrections are independent of native cash revisions")]
    [InlineData("eur")]
    [InlineData("gbp")]
    [InlineData("cad")]
    public void FxCashCorrectionsAreIndependentOfNativeRevisions(string code)
    {
        var currency = R(code);
        // FX correction changes no native allocation revision or amount.
        var historical = Historical(currency);
        var corrections = CorrectionRates(currency, historical);
        var corrected = FxReportingPnl.Compare(Point(At, OldKnowledge, currency, "0", [historical]), Point(End, Later, currency, "0", [historical]), corrections);
        ExactMoneyAssert.Equal("0", Assert.Single(corrected.Native.Positions).PriorCashKnowledgeAdjustment);
        ExactMoneyAssert.Equal("2", corrected.Total!.PriorCashKnowledgeAdjustment);
        var revised = historical with { Revision = 2, KnownAt = Later, Amount = Money("110", currency) };
        var both = FxReportingPnl.Compare(Point(At, OldKnowledge, currency, "0", [historical]), Point(End, Later, currency, "0", [revised]), corrections);
        ExactMoneyAssert.Equal("10", Assert.Single(both.Native.Positions).PriorCashKnowledgeAdjustment);
        ExactMoneyAssert.Equal("13.2", both.Total!.PriorCashKnowledgeAdjustment);
        var restatedRates = new FxReportingMarket(R("usd"), FxReportingNumerics.Policy,
            [new(new(currency, At, Later, FxPnlRateUse.Endpoint), Rate(currency, At, Later, "1.1")),
             new(new(currency, End, Later, FxPnlRateUse.Endpoint), Rate(currency, End, Later, "1.1")),
             new(new(currency, historical.EffectiveAt, Later, FxPnlRateUse.Cash), Rate(currency, historical.EffectiveAt, Later, "1.12"))]);
        ExactMoneyAssert.Equal("0", FxReportingPnl.Compare(Point(At, Later, currency, "0", [revised]), Point(End, Later, currency, "0", [revised]), restatedRates).Total!.PriorCashKnowledgeAdjustment);
    }

    [Theory(DisplayName = "FX P&L: incomplete translation is refused without losing native or gross results")]
    [InlineData("eur")]
    [InlineData("gbp")]
    [InlineData("cad")]
    public void IncompleteTranslationIsRefused(string code)
    {
        var currency = R(code);
        var opening = Opening(currency); var closing = Closing(currency); var rates = EndpointRates(currency);
        var missing = FxReportingPnl.Compare(opening, closing, new(R("usd"), FxReportingNumerics.Policy, []));
        Assert.False(missing.Total is not null || missing.Positions.Single().ErrorCode != "fx_rate_missing", "Missing FX produced a complete reporting total.");
        ExactMoneyAssert.Equal("5", Assert.Single(missing.Native.Positions).EconomicPnl);
        var untyped = FxReportingPnl.Compare(opening with { ValueBases = ImmutableDictionary<AccountingPositionKey, FxPnlValueBasis>.Empty }, closing, rates);
        Assert.False(untyped.Total is not null || untyped.Positions.Single().ErrorCode != "fx_value_basis", "An undeclared native value basis was converted.");
        var fee = new AccountingFlow(Guid.NewGuid(), 1, owner, End, Later, Money("-3", currency), AccountingFlowKind.Commission);
        var missingFee = FxReportingPnl.Compare(opening, closing with { Accounting = closing.Accounting with { Flows = [fee] } }, rates);
        Assert.NotNull(missingFee.Total);
        ExactMoneyAssert.Equal("16", missingFee.Total.EconomicPnl);
        Assert.False(missingFee.Commissions.Amount is not null || missingFee.Positions.Single().Commissions.ErrorCode != "fx_rate_missing",
            "Missing commission FX was reported as a complete fee amount.");
    }
}
