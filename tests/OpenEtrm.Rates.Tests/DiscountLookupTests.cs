using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class DiscountLookupTests
{
    private static readonly DateTimeOffset At = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Start = new(2030, 1, 1);
    private static readonly DateOnly[] Dates = [Start.AddDays(365), Start.AddDays(730), Start.AddDays(1095)];

    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision reference = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ImmutableArray<SeriesKey> series;
    private readonly ImmutableArray<SelectedObservation> observations;
    private readonly MarketSnapshot snapshot;
    private readonly RateCurveDefinition definition;
    private readonly CurrencyDiscountCurve mapping;
    private readonly QuoteSpecification quote;

    public DiscountLookupTests()
    {
        series = Dates.Select(_ => new SeriesKey(revision, Guid.NewGuid())).ToImmutableArray();
        observations = series.Select((s, i) => new SelectedObservation(new(s, InputUse.Variable),
            new(new(revision.CatalogId, Guid.NewGuid()), s, R("source"), ObservationRole.Parameter,
                PublicationState.Final, At, ExactDecimal.Parse(i == 0 ? "0.04" : i == 1 ? "0.08" : "0.12")))).ToImmutableArray();
        snapshot = new MarketSnapshot(Guid.NewGuid(), revision, At, At,
            InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, observations);
        definition = new RateCurveDefinition(new(revision, "discount"), R("USD"), R("source"), RateConventionSet.Parse("actual_365_fixed", "simple", "log_linear_discount", "none", "decimal_per_year"),
            series.Select((s, i) => new RateTenor($"{i + 1}Y", s, Dates[i])).ToImmutableArray(), Guid.NewGuid(), 1);
        mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("USD"), definition);
        quote = new QuoteSpecification(R("quote"), QuoteKind.Outright, R("USD"), R("energy"),
            ExactDecimal.Parse("1"), ExactDecimal.Parse("0.01"), ExactDecimal.Parse("0.01"),
            ExactDecimal.Parse("-100"), ExactDecimal.Parse("100"));
    }

    private ReferenceKey R(string code) => new(reference, code);
    private SidePaymentSchedule Schedule(DateOnly date, QuoteSpecification? selectedQuote = null) =>
        new FixedSide(Guid.NewGuid(), new(ExactDecimal.Parse("3"), selectedQuote ?? quote),
            new(ExactDecimal.Parse("1"), (selectedQuote ?? quote).Quantity), Start, Start.AddDays(1),
            new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), FixedSide.Implementation, selectedQuote ?? quote, SyntheticSideCalendars.Dated(false)).GenerateDatedSchedule();
    private ImmutableArray<SidePaymentKey> ValueKeys() =>
        Dates.Select((date, n) => new SidePaymentKey(Guid.NewGuid(), n, new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), R("USD"))).ToImmutableArray();

    [Fact(DisplayName = "discount lookup: first interior and last exact pillars retain independent rational factors and evidence")]
    public void ExactPillarsRetainIndependentFactorsAndEvidence()
    {
        var plans = Dates.Select(d => Schedule(d)).ToArray();
        var lookup = new CurrencyDefaultDiscounting(plans, snapshot, true, mapping);
        var expected = new[] { "0.961538461538461538", "0.862068965517241379", "0.735294117647058824" };
        for (var i = 0; i < plans.Length; i++)
        {
            var value = lookup.Inputs[plans[i].Payments[0].Key];
            Assert.Equal(expected[i], value.Factor.ToString());
            Assert.Equal(observations[i].Observation.Key, Assert.Single(value.Pillars).Observation);
            Assert.Equal(snapshot, value.Snapshot);
            Assert.Equal(mapping.Id, value.MappingId);
        }
    }

    [Fact(DisplayName = "discount lookup: each bracketing interval uses the declared geometric rule and exact selected neighbors")]
    public void BracketingIntervalsUseTheGeometricRuleAndSelectedNeighbors()
    {
        // With all rates zero the geometric factor is exactly one, including
        // unequal-day weights, independently of a search/interpolation algorithm.
        var zero = snapshot with { Selections = observations.Select(s => s with { Observation = s.Observation with { Value = default } }).ToImmutableArray() };
        var plans = new[] { Schedule(Dates[0].AddDays(1)), Schedule(Dates[1].AddDays(364)) };
        var lookup = new CurrencyDefaultDiscounting(plans, zero, true, mapping);
        for (var i = 0; i < plans.Length; i++)
        {
            var value = lookup.Inputs[plans[i].Payments[0].Key];
            Assert.Equal("1", value.Factor.ToString());
            Assert.Equal(series.Skip(i).Take(2), value.Pillars.Select(p => p.Series));
        }
    }

    [Fact(DisplayName = "discount lookup: before the first pillar the t_0 anchor brackets it; nothing extrapolates after the last")]
    public void AnchorBracketsTheFirstPillarAndNothingExtrapolates()
    {
        var anchored = Assert.Single(new CurrencyDefaultDiscounting([Schedule(Dates[0].AddDays(-1))], snapshot, true, mapping).Inputs.Values);
        Assert.Single(anchored.Pillars);
        Assert.True(anchored.Factor.CompareTo(ExactDecimal.Parse("1")) < 0 && anchored.Factor.CompareTo(ExactDecimal.Parse("0.961538461538461538")) > 0,
            "The t_0 anchor did not bracket the first pillar.");
        Rejects.Code("discount_coverage", () => new CurrencyDefaultDiscounting([Schedule(Dates[^1].AddDays(1))], snapshot, true, mapping));
    }

    [Fact(DisplayName = "discount lookup: independent sides at the same date retain distinct payment keys and exact factors")]
    public void SameDateSidesRetainDistinctKeysAndExactFactors()
    {
        var first = Schedule(Dates[1]); var second = Schedule(Dates[1]);
        var lookup = new CurrencyDefaultDiscounting([first, second], snapshot, true, mapping);
        Assert.Equal(2, lookup.Inputs.Count);
        Assert.NotEqual(first.Payments[0].Key, second.Payments[0].Key);
        Assert.Equal(first.Payments[0].Key, Assert.Single(lookup.Resolve(first, snapshot)).Payment);
        Assert.Equal(second.Payments[0].Key, Assert.Single(lookup.Resolve(second, snapshot)).Payment);
        Assert.All(lookup.Inputs.Values, v =>
        {
            Assert.Equal("0.862068965517241379", v.Factor.ToString());
            Assert.Equal(observations[1].Observation.Key, Assert.Single(v.Pillars).Observation);
        });
    }

    [Fact(DisplayName = "discount lookup: a shared payment date cannot hide a later currency mismatch")]
    public void SharedPaymentDateCannotHideACurrencyMismatch()
    {
        var other = quote with { Currency = R("EUR") };
        Rejects.Code("discount_curve", () => new CurrencyDefaultDiscounting([Schedule(Dates[0]), Schedule(Dates[0], other)], snapshot, true, mapping));
    }

    [Fact(DisplayName = "discount lookup: unused bad and missing pillars still reject an exact first-pillar payment")]
    public void UnusedBadAndMissingPillarsStillReject()
    {
        Rejects.Code("rate_observation", () => new CurrencyDefaultDiscounting([Schedule(Dates[0])], snapshot with
        { Selections = observations.SetItem(2, observations[2] with { Observation = observations[2].Observation with { Source = R("other") } }) }, true, mapping));
        Rejects.Code("missing_observation", () => new CurrencyDefaultDiscounting([Schedule(Dates[0])], snapshot with { Selections = observations.RemoveAt(2) }, true, mapping));
    }

    [Fact(DisplayName = "discount lookup: new scenarios sharing a snapshot id do not reuse earlier rate values")]
    public void ScenariosSharingASnapshotIdDoNotReuseRateValues()
    {
        var plan = Schedule(Dates[0]);
        var first = new CurrencyDefaultDiscounting([plan], snapshot, true, mapping);
        var shocked = snapshot with { Selections = observations.SetItem(0, observations[0] with { Observation = observations[0].Observation with { Value = ExactDecimal.Parse("0.1") } }) };
        var second = new CurrencyDefaultDiscounting([plan], shocked, true, mapping);
        Assert.Equal("0.961538461538461538", first.Inputs[plan.Payments[0].Key].Factor.ToString());
        Assert.Equal("0.909090909090909091", second.Inputs[plan.Payments[0].Key].Factor.ToString());
    }

    [Fact(DisplayName = "discount lookup: duplicate side payment identities remain an error")]
    public void DuplicateSidePaymentIdentitiesAreRejected()
    {
        var plan = Schedule(Dates[0]);
        Rejects.Code("side_payment_factors", () => new CurrencyDefaultDiscounting([plan, plan], snapshot, true, mapping));
    }

    [Fact(DisplayName = "discount lookup: each side receives only its exact currency and payment factors from a shared provider")]
    public void EachSideReceivesOnlyItsOwnFactors()
    {
        var plans = new[] { Schedule(Dates[0]), Schedule(Dates[1], quote with { Currency = R("EUR") }) };
        var context = new CurrencyDefaultDiscounting(plans, snapshot, false, null);
        foreach (var plan in plans)
        {
            var factor = Assert.Single(context.Resolve(plan, snapshot));
            Assert.Equal(plan.Payments[0].Key, factor.Payment);
            Assert.Equal(plan.Currency, factor.Payment.Currency);
            Assert.Equal("1", factor.DiscountFactor.ToString());
            Assert.Equal(DiscountFactorSource.Undiscounted, factor.Source);
            Assert.Equal(snapshot, factor.Snapshot);
        }
        Assert.Empty(context.Resolve(Schedule(Dates[0]), snapshot));
        Rejects.Code("discount_context", () => context.Resolve(plans[0], snapshot with { MarketCutoff = snapshot.MarketCutoff.AddTicks(-1) }));
    }

    [Fact(DisplayName = "discount lookup: a reused side identity cannot reinterpret stored factors at another payment date")]
    public void ReusedSideIdentityCannotReinterpretStoredFactors()
    {
        var original = Schedule(Dates[0]);
        var context = new CurrencyDefaultDiscounting([original], snapshot, false, null);
        var changed = new FixedSide(original.SideId, new UnitPrice(ExactDecimal.Parse("3"), quote),
            new Quantity(ExactDecimal.Parse("1"), quote.Quantity), Start, Start.AddDays(1),
            new DateTimeOffset(Dates[1].ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), FixedSide.Implementation, quote, SyntheticSideCalendars.Dated(false));
        Rejects.Code("side_payment_factors", () => changed.PV(new SideValuationContext(snapshot, context)));
    }

    [Fact(DisplayName = "discount lookup: far-future supported dates keep exact day counts and no implicit extrapolation")]
    public void FarFutureDatesKeepExactDayCounts()
    {
        var future = new DateOnly(2199, 12, 31);
        var terms = definition with { Tenors = [new("far", series[0], future)] };
        var selected = snapshot with { Selections = [observations[0] with { Observation = observations[0].Observation with { Value = default } }] };
        var result = PaymentDiscount.Resolve(true, R("USD"), future, selected, mapping with { Definition = terms });
        Assert.Equal("1", result.Factor.ToString());
        Assert.Equal(future.DayNumber - Start.DayNumber, result.Pillars[0].Days);
        Rejects.Code("rate_domain", () => PaymentDiscount.Resolve(true, R("USD"), future, selected with
        { Selections = [selected.Selections[0] with { Observation = selected.Selections[0].Observation with { Value = ExactDecimal.Parse("-0.1") } }] }, mapping with { Definition = terms }));
    }

    [Fact(DisplayName = "discount lookup: exact physical value keys preserve D94 factors without cash plans")]
    public void PhysicalValueKeysPreserveFactorsWithoutCashPlans()
    {
        var keys = ValueKeys();
        var discounting = new CurrencyDefaultDiscounting(keys, snapshot, true, mapping);
        var factors = discounting.Resolve(keys.Reverse().ToImmutableArray(), snapshot);
        Assert.Equal(keys.Reverse(), factors.Select(x => x.Payment));
        Assert.Equal(["0.735294117647058824", "0.862068965517241379", "0.961538461538461538"], factors.Select(x => x.DiscountFactor.ToString()));
        Assert.All(discounting.Inputs, p =>
        {
            Assert.Equal(mapping.Id, p.Value.MappingId);
            Assert.Single(p.Value.Pillars);
        });
        Rejects.Code("side_payment_factors", () => discounting.Resolve([keys[0] with { Ordinal = 99 }], snapshot));
        Rejects.Code("side_payment_factors", () => discounting.Resolve([keys[0], keys[0]], snapshot));
        Rejects.Code("discount_context", () => discounting.Resolve(keys, snapshot with { MarketCutoff = snapshot.MarketCutoff.AddSeconds(-1) }));
        Rejects.Code("discount_curve_missing", () => new CurrencyDefaultDiscounting(keys, snapshot, true, null));
        Rejects.Code("side_payment_due", () => new CurrencyDefaultDiscounting([keys[0] with { PaymentAt = At.AddDays(-1) }], snapshot, false, null));
        Rejects.Code("discount_coverage", () => new CurrencyDefaultDiscounting([keys[0] with { PaymentAt = new DateTimeOffset(Dates[^1].AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) }], snapshot, true, mapping));
        var empty = new CurrencyDefaultDiscounting(ImmutableArray<SidePaymentKey>.Empty, snapshot, true, null);
        Assert.Empty(empty.Inputs);
        Assert.Empty(empty.Resolve(ImmutableArray<SidePaymentKey>.Empty, snapshot));
    }

    [Fact(DisplayName = "discount lookup: a payment date the curve does not cover is left out on its own; the covered dates keep their factors")]
    public void UncoveredPaymentDateIsLeftOutOnItsOwn()
    {
        var keys = ValueKeys();
        var uncovered = new SidePaymentKey(Guid.NewGuid(), 0, new DateTimeOffset(Dates[^1].AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), R("USD"));
        var covering = CurrencyDefaultDiscounting.Covering([uncovered, .. keys], snapshot, true, mapping, out var left);
        Assert.Equal([uncovered], left);
        Assert.True(covering.Inputs.Keys.ToHashSet().SetEquals(keys), "An uncovered payment date failed or changed the covered ones.");
        var complete = new CurrencyDefaultDiscounting(keys, snapshot, true, mapping);
        Assert.All(keys, k => Assert.Equal(complete.Inputs[k].Factor, covering.Inputs[k].Factor));
        Rejects.Code("discount_curve_missing", () => CurrencyDefaultDiscounting.Covering(keys, snapshot, true, null, out _));
        Rejects.Code("side_payment_due", () => CurrencyDefaultDiscounting.Covering([keys[0] with { PaymentAt = At.AddDays(-1) }], snapshot, true, mapping, out _));
    }
}
