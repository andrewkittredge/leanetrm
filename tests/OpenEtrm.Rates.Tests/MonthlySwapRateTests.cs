using System.Collections.Immutable;
using System.Globalization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class MonthlySwapRateTests
{
    private static ExactDecimal D(int value) => ExactDecimal.Parse(value.ToString(CultureInfo.InvariantCulture));
    private static void Equal(decimal expected, ExactDecimal actual) =>
        Assert.Equal(ExactDecimal.Parse(expected.ToString("0.##################", CultureInfo.InvariantCulture)), actual);

    private static (MonthlySwapFixture Fixture, ScheduledFinancialSwap Swap) UnequalNotionals()
    {
        var two = new MonthlySwapFixture(2); var original = two.Swap(MonthlyQuantityBasis.PerMonth);
        var scheduled = new ScheduledFinancialSwap(Guid.NewGuid(), [
            new(new FixedSide(Guid.NewGuid(),original.Fixed.Price,two.Quote,original.UnitQuantity,[original.Fixed.Periods[0] with{Allocation=new(1,3)},original.Fixed.Periods[1] with{Allocation=new(2,3)}],SyntheticSideCalendars.FixedPeriods([original.Fixed.Periods[0] with{Allocation=new(1,3)},original.Fixed.Periods[1] with{Allocation=new(2,3)}])),D(-1),ExactRatio.One),
            new(new FloatingSide(Guid.NewGuid(),original.Floating.Settlement,two.Quote,original.UnitQuantity,[original.Floating.Periods[0] with{Allocation=new(3,5)},original.Floating.Periods[1] with{Allocation=new(2,5)}],SyntheticSideCalendars.FloatingPeriods([original.Floating.Periods[0] with{Allocation=new(3,5)},original.Floating.Periods[1] with{Allocation=new(2,5)}])),D(1),new(5,6))], true, ScheduledFinancialSwap.Implementation);
        return (two, scheduled);
    }

    [Fact(DisplayName = "an undiscounted intraday payment key has a nominal factor")]
    public void UndiscountedIntradayPaymentIsNominal()
    {
        var two = new MonthlySwapFixture(2);
        var intraday = new SidePaymentKey(Guid.NewGuid(), 0, two.Snapshot.ValuationAt.AddHours(1), two.Quote.Currency);
        var nominal = new CurrencyDefaultDiscounting([intraday], two.Snapshot, false, null);
        Equal(1m, nominal.Inputs[intraday].Factor);
    }

    [Fact(DisplayName = "scheduled swap quantity-weighted par annuity")]
    public void ScheduledSwapParUsesTheQuantityWeightedAnnuity()
    {
        var (two, scheduled) = UnequalNotionals();
        var priced = FinancialSwapValuation.Evaluate(scheduled, two.Model.Build(two.Snapshot, scheduled.Dependencies, cancellation: TestContext.Current.CancellationToken), true, two.Mapping);
        var par = FinancialSwapValuation.ParRate(scheduled, priced.Sides, new AmountFormat(6, CashTieRule.ToEven, false, true));
        var expectedPar = decimal.Round((3.01m * 0.6m * two.Factors[0] + 3.02m * 0.4m * two.Factors[1]) * (5m / 6m) / (two.Factors[0] / 3m + two.Factors[1] * 2m / 3m), 6, MidpointRounding.ToEven);
        Equal(expectedPar, par.Price.Value);
    }

    [Fact(DisplayName = "scheduled swap discount factors and unequal notionals")]
    public void ScheduledSwapPvUsesEachPaymentFactorAndUnequalNotionals()
    {
        var (two, scheduled) = UnequalNotionals();
        var priced = FinancialSwapValuation.Evaluate(scheduled, two.Model.Build(two.Snapshot, scheduled.Dependencies, cancellation: TestContext.Current.CancellationToken), true, two.Mapping);
        var oracle = (-100m * 3m + 150m * 3.01m) * two.Factors[0] + (-200m * 3m + 100m * 3.02m) * two.Factors[1];
        var exact = priced.Instrument.PresentValue.Scale(D(300));
        Equal(decimal.Round(oracle, 12, MidpointRounding.ToEven), exact.ToMoney(new AmountFormat(12, CashTieRule.ToEven, false, true)).Amount);
    }

    // Every declared basis, so a new one fails here until it is qualified.
    public static TheoryData<int, MonthlyQuantityBasis> EveryQuantityBasis()
    {
        var rows = new TheoryData<int, MonthlyQuantityBasis>();
        foreach (var months in new[] { 120, 360 })
        foreach (var basis in Enum.GetValues<MonthlyQuantityBasis>())
            rows.Add(months, basis);
        return rows;
    }

    [Theory(DisplayName = "discounted monthly swap: exact per-payment DF and every shared trade delta")]
    [MemberData(nameof(EveryQuantityBasis))]
    public void DiscountedMonthlySwapKeepsPerPaymentFactorsAndSharedTradeDeltas(int months, MonthlyQuantityBasis basis)
    {
        var f = new MonthlySwapFixture(months);
        var swap = f.Swap(basis);
        var quantity = basis switch
        {
            MonthlyQuantityBasis.PerMonth => 100,
            MonthlyQuantityBasis.TotalEqualMonths => 100 * months,
            MonthlyQuantityBasis.TotalCalendarDays => 100 * f.Days.Sum(),
            _ => throw new Exception("Unqualified monthly quantity basis.")
        };
        var market = f.Model.Build(f.Snapshot, swap.Dependencies, cancellation: TestContext.Current.CancellationToken);
        var expected = Enumerable.Range(0, months).Sum(n => (n + 1) * f.Factors[n] *
            (basis == MonthlyQuantityBasis.TotalCalendarDays ? f.Days[n] : 1));
        var value = FinancialSwapValuation.Price(swap, market, new(D(quantity), f.Quote.Quantity), true, f.Mapping);
        Equal(expected, value.PresentValue.Amount);
        Assert.False(value.Sides.Any(s => s.Payments.Length != months) ||
            value.Sides.SelectMany(s => s.Payments).Any(p => p.Discount.Pillars.Length != 1 ||
                p.Discount.PaymentDate != p.Cashflow.Plan.PaymentDate || p.Discount.Snapshot != f.Snapshot),
            "Monthly PV lost individual payment dates, discount factors or exact inputs.");

        var provider = new CurrencyDefaultDiscounting(swap.Sides.Select(s => s.Side.GenerateSchedule()), f.Snapshot, true, f.Mapping);
        RiskPosition Position(int multiplier) => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), swap.Id,
            new(D(quantity * multiplier), f.Quote.Quantity), new(new Money(default, f.Quote.Currency), f.Quote.Quantity), new(default, f.Quote.Currency));
        var portfolio = new ValuationPortfolio([swap], [Position(1), Position(2)],
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, provider));
        var bump = new QuoteBump(new(f.CommoditySeries[^1], InputUse.Variable), f.Quote.Key,
            PriceUnit.FromQuote(f.Quote), ExactDecimal.Parse("0.01"), QuoteBump.Convention);
        var risk = RiskEngine.Calculate(f.Model, f.Snapshot, portfolio, [bump], RiskEngine.NumericalPolicy, cancellation: TestContext.Current.CancellationToken);
        Assert.False(risk.Work.UniqueValuations != 1 || risk.Work.UnitPricerCalls != 3 || risk.Factors[0].Positions.Length != 2,
            "Every trade must retain its result while sharing the one monthly instrument calculation.");
        foreach (var row in risk.Factors[0].Positions)
        {
            var held = portfolio.Positions.Single(p => p.BindingId == row.BindingId);
            var multiple = held.Quantity.Amount == D(quantity) ? 1 : 2;
            var delta = 100 * multiple * f.Factors[^1] *
                (basis == MonthlyQuantityBasis.TotalCalendarDays ? f.Days[^1] : 1);
            Equal(multiple * expected, row.Base.Amount);
            Equal(delta, row.Delta.Value);
            Equal(delta / 100, row.UpPnl.Amount);
            Equal(0, row.Gamma.Value);
        }
    }
}
