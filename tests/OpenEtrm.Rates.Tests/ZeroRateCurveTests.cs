using System.Globalization;
using OpenEtrm.MarketData;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class ZeroRateCurveTests
{
    private readonly RateFixture f = new();

    private ReferenceKey R(string code) => f.R(code);
    private ZeroRateBuild Build(MarketObservation? value = null, RateCurveDefinition? terms = null, MarketSnapshot? context = null) =>
        new ZeroRateCurve(terms ?? f.Definition).Build(context ?? f.Snapshot with { Selections = [new(new(f.Series, InputUse.Variable), value ?? f.Observation)] });
    private static double DF(ZeroRateBuild result) => double.Parse(result.Values[0].DiscountFactor, CultureInfo.InvariantCulture);
    private static void Near(double expected, double actual) => Assert.Equal(expected, actual, 1e-15);

    [Fact(DisplayName = "simple annual discount factor")]
    public void SimpleAnnualDiscountFactor()
    {
        Near(1 / 1.05, DF(Build()));
        Assert.Equal(ZeroRateCurve.Policy, Build().NumericalPolicy);
    }

    [Fact(DisplayName = "zero rate discounts to one")]
    public void ZeroRateDiscountsToOne() => Near(1, DF(Build(f.Observation with { Value = ExactDecimal.Parse("0") })));

    [Fact(DisplayName = "negative rates produce a factor above one")]
    public void NegativeRatesProduceAFactorAboveOne() => Near(1 / .99, DF(Build(f.Observation with { Value = ExactDecimal.Parse("-0.01") })));

    [Fact(DisplayName = "actual365 fixed counts leap days explicitly")]
    public void Actual365FixedCountsLeapDays()
    {
        var start = DateTimeOffset.Parse("2020-01-01T00:00:00Z", CultureInfo.InvariantCulture);
        Near(1 / (1 + .05 * 366 / 365), DF(Build(terms: f.Definition with { Tenors = [new("T", f.Series, new(2021, 1, 1))] },
            context: f.Snapshot with { ValuationAt = start, MarketCutoff = start, Selections = [new(new(f.Series, InputUse.Variable), f.Observation with { ObservedAt = start })] })));
    }

    [Fact(DisplayName = "unsupported day count is never silently replaced")]
    public void UnsupportedDayCountIsRejected() =>
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("unknown", "simple", "log_linear_discount", "none", "decimal_per_year"));

    [Fact(DisplayName = "unsupported compounding is never silently replaced")]
    public void UnsupportedCompoundingIsRejected() =>
        Rejects.Code("unsupported_rate_convention", () => RateConventionSet.Parse("actual_365_fixed", "semi_annual", "log_linear_discount", "none", "decimal_per_year"));

    [Fact(DisplayName = "missing exact rate observation rejected")]
    public void MissingObservationIsRejected() =>
        Rejects.Code("missing_observation", () => Build(context: f.Snapshot with { Selections = [] }));

    [Fact(DisplayName = "wrong source rejected")]
    public void WrongSourceIsRejected() =>
        Rejects.Code("rate_observation", () => Build(f.Observation with { Source = R("other") }));

    [Fact(DisplayName = "preliminary rate cannot masquerade as final")]
    public void PreliminaryRateIsRejected() =>
        Rejects.Code("rate_observation", () => Build(f.Observation with { State = PublicationState.Preliminary }));

    [Fact(DisplayName = "rate newer than cutoff rejected")]
    public void RateNewerThanCutoffIsRejected() =>
        Rejects.Code("rate_observation", () => Build(f.Observation with { ObservedAt = f.Observation.ObservedAt.AddMinutes(1) }));

    [Fact(DisplayName = "duplicate selected input rejected")]
    public void DuplicateSelectedInputIsRejected() =>
        Rejects.Code("observation_conflict", () => Build(context: f.Snapshot with { Selections = f.Snapshot.Selections.Add(f.Snapshot.Selections[0]) }));

    [Fact(DisplayName = "future rate knowledge cannot enter a past valuation")]
    public void FutureRateKnowledgeIsRejected() =>
        Rejects.Code("rate_snapshot", () => Build(context: f.Snapshot with { MarketCutoff = f.Snapshot.ValuationAt.AddDays(1) }));

    [Fact(DisplayName = "non-UTC context rejected")]
    public void NonUtcContextIsRejected() =>
        Rejects.Code("rate_snapshot", () => Build(context: f.Snapshot with { ValuationAt = f.Snapshot.ValuationAt.ToOffset(TimeSpan.FromHours(1)) }));

    [Fact(DisplayName = "unsupported rate date rejected")]
    public void UnsupportedRateDateIsRejected() =>
        Rejects.Code("rate_date", () => Build(context: f.Snapshot with { ValuationAt = new(2300, 1, 1, 0, 0, 0, TimeSpan.Zero) }));

    [Fact(DisplayName = "matured pillar cannot silently roll")]
    public void MaturedPillarIsRejected() =>
        Rejects.Code("rate_maturity", () => Build(terms: f.Definition with { Tenors = [new("T", f.Series, new(2021, 1, 1))] }));

    [Fact(DisplayName = "ambiguous maturity order rejected")]
    public void AmbiguousMaturityOrderIsRejected() =>
        Rejects.Code("rate_definition", () => Build(terms: f.Definition with { Tenors = [new("A", f.Series, new(2022, 1, 1)), new("B", new(f.Revision, Guid.NewGuid()), new(2021, 6, 1))] }));

    [Fact(DisplayName = "unsupported rate domain rejected")]
    public void UnsupportedRateDomainIsRejected() =>
        Rejects.Code("rate_domain", () => Build(f.Observation with { Value = ExactDecimal.Parse("2") }));

    [Fact(DisplayName = "nonpositive implied factor rejected")]
    public void NonpositiveImpliedFactorIsRejected() =>
        Rejects.Code("rate_domain", () => Build(f.Observation with { Value = ExactDecimal.Parse("-0.1") }, terms: f.Definition with { Tenors = [new("T", f.Series, new(2042, 1, 1))] }));

    [Fact(DisplayName = "rational division has an exact declared 18-digit result")]
    public void RationalDivisionHasAnExact18DigitResult()
    {
        var v = Build().Values[0];
        Assert.Equal("0.952380952380952381", v.DiscountFactor);
        Assert.Equal(365, v.Days);
    }

    [Fact(DisplayName = "display division uses six-digit even ties directly from rational")]
    public void DisplayDivisionUsesSixDigitEvenTies()
    {
        var v = Build(f.Observation with { Value = ExactDecimal.Parse("0.024") }).Values[0];
        Assert.Equal("0.9765625", v.DiscountFactor);
        Assert.Equal("0.976562", v.DisplayDiscountFactor);
    }

    [Fact(DisplayName = "18-digit rational division uses ties to even")]
    public void EighteenDigitDivisionUsesTiesToEven() =>
        Assert.Equal("0.745058059692382812", Build(f.Observation with { Value = ExactDecimal.Parse("0.34217728") }).Values[0].DiscountFactor);

    [Fact(DisplayName = "parallel repeatability has no global evaluation date")]
    public void ParallelBuildsAreRepeatable()
    {
        var expected = Build().Values[0].DiscountFactor;
        Parallel.For(0, 500, _ => Assert.Equal(expected, Build().Values[0].DiscountFactor));
    }
}
