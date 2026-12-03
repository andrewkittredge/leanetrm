using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class LifecycleCurrencyTests
{
    private static readonly DateTimeOffset Midnight = new(2031, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset At = Midnight.AddHours(6);
    private static readonly DateTimeOffset Horizon = At.AddDays(1);
    private static readonly DateTimeOffset Due = Midnight.AddDays(2).AddHours(12);

    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision reference = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly SeriesKey[] series;
    private readonly MarketSnapshot source;
    private readonly SidePaymentKey payment;
    private readonly ISideDiscounting provider;

    public LifecycleCurrencyTests()
    {
        series = Enumerable.Range(0, 4).Select(_ => new SeriesKey(revision, Guid.NewGuid())).ToArray();
        var observations = series.Select(s => new MarketObservation(new(revision.CatalogId, Guid.NewGuid()), s, R("source"), ObservationRole.Parameter,
            PublicationState.Final, Midnight, ExactDecimal.Parse("0.36"))).ToArray();
        source = new MarketSnapshot(Guid.NewGuid(), revision, At, At, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [.. observations.Select(o => new SelectedObservation(new(o.Series, InputUse.Variable), o))]).WithKnowledge(Guid.NewGuid(), At);
        var definition = new RateCurveDefinition(new(revision, "rates"), R("usd"), R("source"),
            RateConventionSet.Parse("actual_360", "simple", "linear_zero", "none", "decimal_per_year"),
            [.. new[] { 1, 2, 4, 8 }.Select((n, i) => new RateTenor(n + "D", series[i], new DateOnly(2031, 1, 1).AddDays(n)))], Guid.NewGuid(), 1);
        var mapping = new CurrencyDiscountCurve(Guid.NewGuid(), R("usd"), definition);
        payment = new SidePaymentKey(Guid.NewGuid(), 0, Due, R("usd")) { Timing = ValueTimingKind.Instant };
        provider = new LifecycleCurrencyDiscounting(mapping, source, RateDiscountTiming.Version, ClockChange.FrozenInputs);
    }

    private ReferenceKey R(string code) => new(reference, code);
    private string CashValue(ISideDiscounting selected)
    {
        var component = new CashProjection(new(new AccountingOwnerKey(AccountingOwnerKind.NativeHolding, Guid.NewGuid()), Guid.NewGuid(), Guid.NewGuid()), R("usd"), At.AddHours(1), Due, source);
        var model = new CurveModel(revision, reference, [], [], [], [], [], [new(R("rate"), NumericKind.Dimensionless, null, null, ExactDecimal.Parse("-0.1"), ExactDecimal.Parse("1"))],
            series.Select(s => new MarketSeries(s, null, null, R("rate"))));
        var policy = new LifecycleProjectionPolicy(LifecycleProjectionPolicy.Version, LifecycleProjectionPolicy.Linear, LifecycleProjectionPolicy.PayAtDue,
            LifecycleProjectionPolicy.Nominal, LifecycleProjectionPolicy.Numerics, LifecycleProjectionPolicy.HeldNonPrice, LifecycleProjectionPolicy.DeclaredCurveExpiry, LifecycleProjectionPolicy.RetainPhysical);
        var end = new LifecycleProjectionHorizon(new(Guid.NewGuid(), "synthetic_close", 1), R("calendar"), [new(new(2031, 1, 2), Horizon, 0)]);
        var prepared = LifecycleProjection.Prepare(model, source, end, policy, [component], [], ImmutableDictionary<ReferenceKey, ISideDiscounting>.Empty.Add(R("usd"), selected));
        return prepared.Evaluate("cash", []).Values.Single().ResidualValue.ToExactString();
    }
    private Changed With(Func<SidePaymentFactor, SidePaymentFactor> change) => new((IProjectionCurrencyCurve)provider, change);

    [Fact(DisplayName = "lifecycle currency curve: ordinary opening PV uses the selected exact-instant curve without a clock roll")]
    public void OpeningPvNeedsNoClockRoll()
    {
        Assert.Equal("0.997755672276703731", Assert.Single(provider.ResolveForValuation([payment], source, source.ValuationAt, null)).DiscountFactor.ToString());
        Rejects.Code("discount_context", () => provider.ResolveForValuation([payment], source, Horizon, null));
        Rejects.Code("discount_context", () => provider.ResolveForValuation([payment], source, source.ValuationAt, "unsupported_clock"));
    }

    [Fact(DisplayName = "lifecycle currency curve: exact intraday conditional cash and retained three-pillar source evidence")]
    public void ConditionalFactorRetainsSourceEvidence()
    {
        var conditional = Assert.Single(provider.ResolveForValuation([payment], source, Horizon, ClockChange.FrozenInputs));
        // Independent source-day simple discount factors are rounded to18 places,
        // linearly interpolated at each instant, then divided once, half-even.
        Assert.False(conditional.DiscountFactor.ToString() != "0.9987531789458179" || conditional.RateDefinition?.Timing?.CalculationAt != Horizon ||
            !conditional.Snapshot.HasSameInputs(source) || conditional.RateDefinition.Pillars.Length != 3,
            "Lifecycle currency cash lost its exact conditional factor, actual source pins or required pillar geometry.");
        Assert.Equal("99.87531789458179", CashValue(provider));
    }

    [Fact(DisplayName = "lifecycle currency curve: a factor changed from its conditional curve evidence is refused")]
    public void ChangedConditionalFactorsAreRefused()
    {
        Rejects.Code("discount_curve", () => CashValue(With(f => f with { DiscountFactor = ExactDecimal.Parse("1") })));
        Rejects.Code("discount_timing", () => CashValue(With(f=>f with{RateDefinition=f.RateDefinition! with{
            Timing=f.RateDefinition.Timing! with{CalculationAt=Horizon.AddHours(1)}}})));
        Rejects.Code("discount_curve", () => CashValue(With(f=>f with{RateDefinition=f.RateDefinition! with{
            Pillars=f.RateDefinition.Pillars.RemoveAt(1)}})));
        Rejects.Code("risk_dependency", () => CashValue(With(f => f with { RateDefinition = f.RateDefinition! with { Timing = null } })));
    }

    [Fact(DisplayName = "lifecycle currency curve: other knowledge and a payment crossing are refused; a new cash membership reuses the captured term structure")]
    public void CapturedTermStructureIsReusedOnlyInItsOwnContext()
    {
        Rejects.Code("discount_context", () => provider.Resolve([payment], source.WithKnowledge(Guid.NewGuid(), source.Knowledge!.KnownAt)));
        Rejects.Code("valuation_time_event", () => provider.ResolveForValuation([payment], source, Due, ClockChange.FrozenInputs));
        var second = new SidePaymentKey(Guid.NewGuid(), 1, Due, R("usd")) { Timing = ValueTimingKind.Instant };
        Assert.Equal("0.997755672276703731", Assert.Single(provider.Resolve([second], source)).DiscountFactor.ToString());
    }

    private sealed record CashProjection(AccountingPositionKey Owner, ReferenceKey Currency, DateTimeOffset At, DateTimeOffset Due, MarketSnapshot SourceSnapshot) : ILifecycleProjection
    {
        public string Implementation => "synthetic_currency_cash_projection_v1";
        public ImmutableArray<CurveRequest> Dependencies => [];
        public LifecycleProjectionState Opening => new([], []);
        public ImmutableArray<LifecycleProjectionEvent> Events => [new(LifecycleProjectionEvent.ScopedId(Owner, Guid.Parse("22000000-0000-0000-0000-000000000001")), At, [], "cash")];
        public ImmutableArray<LifecycleProjectionEvent> EventsFor(DateTimeOffset horizon) => [.. Events.Where(e => e.At <= horizon)];
        public LifecycleProjectionState Apply(LifecycleProjectionEvent occurrence, LifecycleProjectionState state, LifecycleProjectionContext context) =>
            state with { Cash = state.Cash.Add(new(occurrence.Id, At, Due, ExactMoney.Parse("100", Currency))) };
    }
    private sealed class Changed(IProjectionCurrencyCurve source, Func<SidePaymentFactor, SidePaymentFactor> change) : IProjectionCurrencyCurve
    {
        public ReferenceKey Currency => source.Currency;
        public MarketSnapshot SourceSnapshot => source.SourceSnapshot;
        public ProjectionCurrencyCurveKey CurveIdentity => source.CurveIdentity;
        public string TimingPolicy => source.TimingPolicy;
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> keys, MarketSnapshot snapshot) => [.. source.Resolve(keys, snapshot).Select(change)];
        public ImmutableArray<SidePaymentFactor> ResolveForValuation(ImmutableArray<SidePaymentKey> keys, MarketSnapshot snapshot, DateTimeOffset at, string? policy) =>
            [.. source.ResolveForValuation(keys, snapshot, at, policy).Select(change)];
    }
}
