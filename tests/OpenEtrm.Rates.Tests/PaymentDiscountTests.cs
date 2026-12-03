using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class PaymentDiscountTests
{
    private readonly RateFixture f = new();

    private ReferenceKey R(string code) => f.R(code);
    private MarketSnapshot Snapshot => f.Snapshot;
    private RateCurveDefinition Definition => f.Definition;

    [Fact(DisplayName = "discounting false uses one without any default mapping or rate observations")]
    public void UndiscountedUsesOneWithoutRateInputs()
    {
        var value = PaymentDiscount.Resolve(false, R("currency"), new(2021, 7, 1), Snapshot with { Selections = [] }, null);
        Assert.Equal("1", value.Factor.ToString());
        Assert.Null(value.MappingId);
        Assert.Null(value.Curve);
        Assert.Empty(value.Observations);
    }

    [Fact(DisplayName = "currency default discount retains exact mapping curve snapshot and selected pillar evidence")]
    public void CurrencyDefaultRetainsExactEvidence()
    {
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("currency"), Definition);
        var value = PaymentDiscount.Resolve(true, R("currency"), new(2022, 1, 1), Snapshot, mapping);
        Assert.Equal("0.952380952380952381", value.Factor.ToString());
        Assert.Equal(mapping.Id, value.MappingId);
        Assert.Equal(Definition.Key, value.Curve);
        Assert.Equal(Snapshot, value.Snapshot);
        Assert.Equal(f.Observation.Key, Assert.Single(value.Observations));
        Assert.Equal(ZeroRateCurve.Policy, value.RateNumericalPolicy);
        Assert.Equal(Definition.Conventions, value.Conventions);
    }

    [Fact(DisplayName = "discount default does not cross currency definition context or coverage")]
    public void DefaultDoesNotCrossCurrencyDefinitionContextOrCoverage()
    {
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("currency"), Definition);
        Rejects.Code("discount_curve_missing", () => PaymentDiscount.Resolve(true, R("currency"), new(2022, 1, 1), Snapshot, null));
        Rejects.Code("discount_curve", () => PaymentDiscount.Resolve(true, R("other"), new(2022, 1, 1), Snapshot, mapping));
        Rejects.Code("rate_snapshot", () => PaymentDiscount.Resolve(true, R("currency"), new(2022, 1, 1), Snapshot with { Definitions = new(Guid.NewGuid(), Guid.NewGuid()) }, mapping));
        // Before the first pillar the t_0 anchor (factor 1) is the left bracket (D359).
        var anchored = PaymentDiscount.Resolve(true, R("currency"), new(2021, 7, 1), Snapshot, mapping);
        Assert.Single(anchored.Pillars);
        Assert.True(anchored.Factor.CompareTo(ExactDecimal.Parse("1")) < 0 && anchored.Factor.CompareTo(ExactDecimal.Parse("0.952380952380952381")) > 0,
            "The t_0 anchor did not bracket the first pillar");
        Rejects.Code("discount_coverage", () => PaymentDiscount.Resolve(true, R("currency"), new(2023, 1, 1), Snapshot, mapping));
        Rejects.Code("discount_curve", () => PaymentDiscount.Resolve(true, R("currency"), new(2022, 1, 1), Snapshot, mapping with { Id = Guid.Empty }));
    }

    [Fact(DisplayName = "currency default interpolates only bracketing factors in the complete selected rate context")]
    public void CurrencyDefaultInterpolatesOnlyBracketingFactors()
    {
        var nextSeries = new SeriesKey(f.Revision, Guid.NewGuid());
        var first = new DateOnly(2022, 1, 1); var second = first.AddDays(181);
        var terms = Definition with { Tenors = [new("1Y", f.Series, first), new("18M", nextSeries, second)] };
        var selected = Snapshot with { Selections = Snapshot.Selections.Add(new(new(nextSeries, InputUse.Variable), f.Observation with { Key = new(f.Revision.CatalogId, Guid.NewGuid()), Series = nextSeries, Value = ExactDecimal.Parse("0.1") })) };
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("currency"), terms);
        var rates = new ZeroRateCurve(terms).Build(selected);
        var expected = DiscountInterpolation.Factor(first, ExactDecimal.Parse(rates.Values[0].DiscountFactor), second, ExactDecimal.Parse(rates.Values[1].DiscountFactor), first.AddDays(30), DiscountInterpolation.Policy);
        var value = PaymentDiscount.Resolve(true, R("currency"), first.AddDays(30), selected, mapping);
        Assert.Equal(expected, value.Factor);
        Assert.Equal(2, value.Observations.Length);
        Assert.Equal(selected, value.Snapshot);
        Rejects.Code("missing_observation", () => PaymentDiscount.Resolve(true, R("currency"), first.AddDays(30), Snapshot, mapping));
    }

    [Fact(DisplayName = "undiscounted helper still requires structurally exact currency context and future payment")]
    public void UndiscountedStillRequiresExactContextAndFuturePayment()
    {
        Rejects.Code("discount_context", () => PaymentDiscount.Resolve(false, default, new(2022, 1, 1), Snapshot, null));
        Rejects.Code("discount_context", () => PaymentDiscount.Resolve(false, R("currency"), new(2022, 1, 1), Snapshot with { Id = Guid.Empty }, null));
        Rejects.Code("discount_context", () => PaymentDiscount.Resolve(false, R("currency"), new(2022, 1, 1), Snapshot with { ValuationAt = Snapshot.ValuationAt.ToOffset(TimeSpan.FromHours(1)) }, null));
        Rejects.Code("discount_context", () => PaymentDiscount.Resolve(false, R("currency"), new(2020, 1, 1), Snapshot, null));
    }

    [Fact(DisplayName = "payment-day value is nominal without rate observations or a rate mapping")]
    public void PaymentDayValueIsNominal()
    {
        var selected = Snapshot with { ValuationAt = Snapshot.ValuationAt.AddHours(12), Selections = [] };
        var today = DateOnly.FromDateTime(selected.ValuationAt.UtcDateTime);
        var value = PaymentDiscount.Resolve(true, R("currency"), today, selected, null);
        Assert.False(value.Factor != ExactDecimal.Parse("1") || !value.Pillars.IsEmpty || value.Curve is not null,
            "Same-day cash acquired a discount factor or rate dependency.");
        var key = new SidePaymentKey(Guid.NewGuid(), 0, Snapshot.ValuationAt, R("currency"));
        var provider = new CurrencyDefaultDiscounting([key], Snapshot, true, null);
        var rolled = Assert.Single(provider.ResolveForValuation([key], Snapshot, Snapshot.ValuationAt.AddHours(8), ClockChange.FrozenInputs));
        Assert.False(rolled.DiscountFactor != ExactDecimal.Parse("1") || rolled.RateDefinition is not null || rolled.Source != DiscountFactorSource.PaymentDay,
            "An intraday payment-day clock roll acquired a curve or changed nominal cash.");
    }

    [Fact(DisplayName = "same-date instant values retain their rate contract independently of standard cash")]
    public void SameDateInstantValuesRetainTheirRateContract()
    {
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("currency"), Definition);
        var at = Snapshot.ValuationAt.AddHours(8);
        var selected = Snapshot with { ValuationAt = at };
        var cash = new SidePaymentKey(Guid.NewGuid(), 0, Snapshot.ValuationAt, R("currency"));
        var instant = new SidePaymentKey(Guid.NewGuid(), 1, Snapshot.ValuationAt.AddHours(18), R("currency")) { Timing = ValueTimingKind.Instant };
        Rejects.Code("discount_curve_missing", () => new CurrencyDefaultDiscounting([cash, instant], selected, true, null));
        foreach (var keys in new[] { ImmutableArray.Create(cash, instant), ImmutableArray.Create(instant, cash) })
        {
            var discounting = new CurrencyDefaultDiscounting(keys, selected, true, mapping);
            var factors = discounting.Resolve(keys, selected);
            Assert.False(factors.Single(x => x.Payment == cash).Source != DiscountFactorSource.PaymentDay ||
                factors.Single(x => x.Payment == instant).Source != DiscountFactorSource.CurrencyDefault ||
                discounting.Inputs[instant].Timing != ValueTimingKind.Instant || discounting.Inputs[instant].Curve != Definition.Key,
                "A date-only cache or nominal shortcut erased an instant's selected rate contract.");
            Rejects.Code("valuation_time_event", () => discounting.ResolveForValuation([instant], selected, instant.PaymentAt, ClockChange.FrozenInputs));
        }
    }
}
