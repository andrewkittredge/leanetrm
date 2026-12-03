using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class InstantCashDiscountTests
{
    private static readonly DateTimeOffset Midnight = new(2031, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset At = Midnight.AddHours(6);

    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision refs = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly MarketObservation observation;
    private readonly MarketSnapshot snapshot;
    private readonly TimedCashPayment cash;
    private readonly Guid binding = Guid.NewGuid();
    private readonly Trade trade;
    private readonly RecordedCashValuation state;
    private readonly CurveModel model;
    private readonly InstantCurrencyDiscounting discounting;

    public InstantCashDiscountTests()
    {
        var series = new SeriesKey(revision, Guid.NewGuid());
        observation = new MarketObservation(new(revision.CatalogId, Guid.NewGuid()), series, R("source"), ObservationRole.Parameter,
            PublicationState.Final, Midnight, ExactDecimal.Parse("0.36"));
        snapshot = new MarketSnapshot(Guid.NewGuid(), revision, At, At, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [new(new(series, InputUse.Variable), observation)]).WithKnowledge(Guid.NewGuid(), Midnight.AddDays(1));
        var conventions = RateConventionSet.Parse("actual_360", "simple", "log_linear_discount", "none", "decimal_per_year");
        var definition = new RateCurveDefinition(new(revision, "rates"), R("usd"), R("source"), conventions,
            [new("1D", series, new(2031, 1, 2))], Guid.NewGuid(), 1);
        cash = new TimedCashPayment(R("usd"), Midnight.AddHours(18));
        trade = new Trade(Guid.NewGuid(), Guid.NewGuid(), [new(binding, cash, new(ExactDecimal.Parse("100"), cash.Currency))]);
        state = new RecordedCashValuation(trade, binding, [], RecordedCashValuation.Policy, snapshot.Knowledge!.ContextId, snapshot.Knowledge.KnownAt);
        model = new CurveModel(revision, refs, [], [], [], [], [], [new(R("rate"), NumericKind.Dimensionless, null, null, ExactDecimal.Parse("-0.1"), ExactDecimal.Parse("1"))],
            [new(series, null, null, R("rate"))]);
        discounting = new InstantCurrencyDiscounting([cash.Payment], snapshot, new(Guid.NewGuid(), R("usd"), definition), RateDiscountTiming.Version);
    }

    private ReferenceKey R(string name) => new(refs, name);
    private string Value(ISideDiscounting provider)
    {
        var setup = new ValuationSetup(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, provider)
        { BindingStates = ImmutableDictionary<MeasureBinding, IBindingValuationState>.Empty.Add(new(trade.Id, binding), state) };
        return RiskEngine.CalculateExact(RiskEngine.Prepare(model, snapshot, [ValuationPortfolio.FromTrades([trade], setup)]), [], RiskEngine.ExactNumericalPolicy)
            .Groups.Single().BaseValues.Single().Value.ToExactString();
    }

    [Fact(DisplayName = "timed cash currency discounting: same-day cash PV uses the shared black-box pricer and exact retained rate evidence")]
    public void SameDayCashPvUsesTheSharedPricerAndRetainedRateEvidence()
    {
        Assert.Equal("99.9500374718960779", Value(discounting));
        var factor = Assert.Single(discounting.Resolve([cash.Payment], snapshot));
        Assert.Equal(observation, Assert.Single(factor.RateDefinition!.Pillars).Observation);
    }

    [Fact(DisplayName = "timed cash currency discounting: a supplied factor that departs from its native rate evidence is refused")]
    public void ChangedFactorsAreRefused()
    {
        var supplied = Assert.Single(discounting.Resolve([cash.Payment], snapshot));
        Rejects.Code("discount_curve", () => Value(new ChangedFactor(supplied with { DiscountFactor = ExactDecimal.Parse("1") })));
        Rejects.Code("discount_curve", () => Value(new ChangedFactor(supplied with { DiscountFactor = ExactDecimal.Parse("1"), RateDefinition = supplied.RateDefinition! with { Timing = null } })));
        Rejects.Code("discount_curve", () => Value(new ChangedFactor(supplied with { DiscountFactor = ExactDecimal.Parse("1"), RateDefinition = supplied.RateDefinition! with { Timing = null, CurveTerms = null } })));
        Rejects.Code("discount_curve", () => Value(new ChangedFactor(supplied with { RateDefinition = null })));
    }

    [Fact(DisplayName = "timed cash currency discounting: clock rolls and other knowledge or inputs are refused")]
    public void ClockRollsAndOtherContextsAreRefused()
    {
        Rejects.Code("discount_roll_unsupported", () => ((ISideDiscounting)discounting).ResolveForValuation([cash.Payment], snapshot, At.AddMinutes(1), ClockChange.FrozenInputs));
        var otherKnowledge = new MarketSnapshot(snapshot.Id, revision, At, At, snapshot.SelectionPolicy, snapshot.Selections)
            .WithKnowledge(Guid.NewGuid(), snapshot.Knowledge!.KnownAt);
        Rejects.Code("discount_context", () => discounting.Resolve([cash.Payment], otherKnowledge));
        Rejects.Code("discount_context", () => discounting.Resolve([cash.Payment], snapshot with{Selections=[snapshot.Selections[0] with{
            Observation=observation with{Value=ExactDecimal.Parse("0.37")}}]}));
    }

    private sealed class ChangedFactor(SidePaymentFactor factor) : ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> payments, MarketSnapshot snapshot) => [factor];
    }
}
