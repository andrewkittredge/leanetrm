using System.Collections.Immutable;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Calculation;

namespace OpenEtrm.MarketData.Crude;

[EconomicDefinition("crude_assessment_bindings_v1")]
public sealed record CrudeAssessmentBindings([property: IdentityField] ImmutableArray<AssessmentPriceLookup> Observations);
public sealed record CrudeAssessmentObservation(int Ordinal, ObservationKey Observation);
public sealed record CrudeFinalAssessment(ExactUnitPrice Price, ImmutableArray<CrudeAssessmentObservation> Observations);

[EconomicDefinition(Implementation)]
public sealed record CrudeAssessmentSide : Side
{
    public const string Implementation = "crude_monthly_assessment_cash_v1";
    [IdentityField] public QuoteSpecification Quote { get; }
    [IdentityField] public DateOnly PricingMonth { get; }
    [IdentityField] public AssessmentPublicationTime Publication { get; }
    [IdentityField] public ImmutableArray<AssessmentPriceLookup> Observations { get; }
    [IdentityField] public UnitPrice Differential { get; }
    [IdentityField] public DateTimeOffset DeliveryFrom { get; }
    [IdentityField] public DateTimeOffset DeliveryTo { get; }
    [IdentityField] public UnitPrice ProvisionalPrice { get; }
    [IdentityField] public DateTimeOffset ProvisionalDueAt { get; }
    [IdentityField] public DateTimeOffset FinalDueAt { get; }
    public ReferenceKey Currency => Quote.Currency;
    public Quantity UnitQuantity => new(ExactDecimal.Parse("1"), Quote.Quantity);
    public override DefinitionIdentity PricingBindingIdentity => DefinitionIdentity.For(new CrudeAssessmentBindings(Observations));
    public override ImmutableArray<CurveRequest> Dependencies => [.. Observations.Select(o => o.Forecast.Market).Distinct()];
    public override ImmutableArray<CurveRequest> DependenciesAt(MarketSnapshot snapshot) =>
        [.. Observations.Select(o => o.ProjectionAt(snapshot)).OfType<CurveRequest>().Distinct()];
    private readonly Lazy<SidePaymentSchedule> schedule;

    public CrudeAssessmentSide(Guid id, QuoteSpecification quote, DateOnly pricingMonth, AssessmentPublicationTime publication,
        ImmutableArray<AssessmentPriceLookup> observations, UnitPrice differential, DateTimeOffset deliveryFrom, DateTimeOffset deliveryTo,
        UnitPrice provisionalPrice, DateTimeOffset provisionalDueAt, DateTimeOffset finalDueAt, SideCalendarPolicy calendarPolicy) : base(id, calendarPolicy)
    {
        CalendarPolicy.RequirePurposes(true, true, true);
        if (quote is null || quote.Kind != QuoteKind.Outright || quote.Multiplier != ExactDecimal.Parse("1") || pricingMonth.Day != 1 ||
            publication is null || publication.Clock.Revision != quote.Key.Revision || observations.IsDefaultOrEmpty || observations.Length > 31 ||
            observations.Any(o => o is null) || differential?.Unit != PriceUnit.FromQuote(quote) || provisionalPrice?.Unit != PriceUnit.FromQuote(quote)) throw Invalid();
        var window = new CrudeDeliveryWindow(deliveryFrom, deliveryTo);
        CalendarPolicy.For(CalendarPurpose.Delivery).RequireCoverage(window.DateFrom, window.DateTo);
        var calendar = CalendarPolicy.For(CalendarPurpose.Observation);
        calendar.RequireCoverage(pricingMonth, pricingMonth.AddMonths(1));
        var eligible = calendar.BusinessDays.Dates.Where(day => day >= pricingMonth && day < pricingMonth.AddMonths(1)).ToArray();
        if (!eligible.SequenceEqual(observations.Select(o => o.Assessment.From))) throw Invalid();
        var source = observations[0].Assessment;
        for (var n = 0; n < observations.Length; n++)
        {
            var lookup = observations[n]; var actual = lookup.Assessment;
            if (actual.Ordinal != n || actual.Quote != quote || actual.Series != source.Series || actual.Source != source.Source ||
                actual.Market != source.Market || actual.Role != source.Role || actual.FixingAt != publication.At(actual.From)) throw Invalid();
        }
        if (!TradingInstant.IsSupported(provisionalDueAt) || !TradingInstant.IsSupported(finalDueAt) || finalDueAt < observations[^1].Assessment.FixingAt)
            throw Invalid();
        PaymentDatePolicy.RequireCompletion(provisionalDueAt, deliveryTo); PaymentDatePolicy.RequireCompletion(finalDueAt, deliveryTo);
        CalendarPolicy.RequirePayment(window.DateFrom, window.DateTo, provisionalDueAt, null);
        CalendarPolicy.RequirePayment(window.DateFrom, window.DateTo, finalDueAt, null);
        Quote = quote; PricingMonth = pricingMonth; Publication = publication; Observations = observations; Differential = differential;
        DeliveryFrom = deliveryFrom; DeliveryTo = deliveryTo; ProvisionalPrice = provisionalPrice;
        ProvisionalDueAt = provisionalDueAt; FinalDueAt = finalDueAt;
        schedule = new(() =>
        {
            var one = ExactDecimal.Parse("1");
            var row = new ScheduleRow(Id, window.DateFrom, window.DateTo, FinalDueAt, Currency, UnitQuantity,
                null, FloatingAveraging.ObservationArithmetic, null, [.. Observations.Select(o => new SchedulePriceTerm(one, o, Differential))],
                Implementation, [.. Observations.Select((_, n) => new FloatingObservationApplication(window.DateFrom, window.DateTo, n, one, Implementation))], Implementation);
            return new(Id, Currency, UnitQuantity, Implementation, [new ScheduleRow(row, Id, 0, new(1, 1, Quote.Quantity))]);
        });
    }
    public override SidePaymentSchedule GenerateSchedule() => schedule.Value;
    public CrudeFinalAssessment FinalPrice(ContractObservationPricing pricing)
    {
        if (pricing is null || Observations.Any(o => o.Assessment.FixingAt > pricing.Plan.Context.ValuationAt))
            throw new MarketDataException("crude_assessment_unfixed", "Every booked assessment publication must be due before final cash is determined.");
        var scenario = ConnectedScenario.Base(pricing.Plan);
        var sources = Observations.Select(o => pricing.Resolve(o.Assessment, scenario)).ToArray();
        if (sources.Any(p => p.State != SchedulePriceState.Actual || p.Lineage.Count != 1))
            throw new MarketDataException("crude_assessment_evidence", "Final cash requires one qualified final source observation for every booked publication.");
        var price = sources.Select(p => p.Price).Aggregate((sum, next) => sum.Add(next)).Divide(sources.Length)
            .Add(ExactUnitPrice.FromPrice(Differential));
        return new(price, [.. sources.Select((p, n) => new CrudeAssessmentObservation(n, p.Lineage.Single()))]);
    }
    public override SideValuation PV(SideValuationContext context) => SideValuationContext.EvaluatePaymentSide(context, this, GenerateSchedule());
    private static MarketDataException Invalid() => new("crude_assessment_terms", "Retain one complete named-month calendar, assessment series, publication clock, explicit forecasts and signed cash terms.");
}
