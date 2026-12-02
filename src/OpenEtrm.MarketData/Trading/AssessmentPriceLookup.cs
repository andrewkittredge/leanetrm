using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Trading;

[EconomicDefinition("assessment_publication_time_v1")]
public sealed record AssessmentPublicationTime
{
    [IdentityField] public ReferenceKey Clock { get; }
    [IdentityField] public string Rules { get; }
    [IdentityField] public string Fingerprint { get; }
    [IdentityField] public int Minute { get; }
    private readonly PowerClock captured;
    public AssessmentPublicationTime(ReferenceKey clock, string rules, string fingerprint, TimeOnly time)
    {
        Money.RequireKey(clock);
        if (time.Ticks % TimeSpan.TicksPerMinute != 0) throw AssessmentPriceLookup.Invalid();
        captured = PowerClock.Restore(rules, fingerprint);
        Clock = clock; Rules = rules; Fingerprint = fingerprint; Minute = time.Hour * 60 + time.Minute;
    }
    public DateTimeOffset At(DateOnly day) => captured.AtLocal(day, TimeOnly.MinValue.AddMinutes(Minute)).ToUniversalTime();
}

// Two explicit qualified sources share a publication coordinate. Selection never
// treats the latest assessment as a forecast or a forecast as a missing fixing.
[EconomicDefinition(Implementation)]
public sealed record AssessmentPriceLookup
{
    public const string Implementation = "assessment_price_source_v1";
    [IdentityField] public ContractObservationLookup Assessment { get; }
    [IdentityField] public ContractObservationLookup Forecast { get; }
    public AssessmentPriceLookup(ContractObservationLookup assessment, ContractObservationLookup forecast, string implementation)
    {
        if (assessment is null || forecast is null || implementation != Implementation) throw Invalid();
        assessment.Validate(); forecast.Validate();
        if (assessment.Quote != forecast.Quote || assessment.Observation != forecast.Observation ||
            assessment.Contract.Kind != ContractKind.Forward || forecast.Contract.Kind != ContractKind.Forward ||
            assessment.ExpiryPolicy != ContractObservationExpiry.RequireLive || forecast.ExpiryPolicy != ContractObservationExpiry.RequireLive)
            throw Invalid();
        Assessment = assessment; Forecast = forecast;
    }
    public ContractObservationLookup Select(DateTimeOffset valuationAt)
    {
        if (!TradingInstant.IsSupported(valuationAt)) throw Invalid();
        return Assessment.FixingAt <= valuationAt ? Assessment : Forecast;
    }
    public CurveRequest? ProjectionAt(MarketSnapshot snapshot) =>
        Assessment.FixingAt > snapshot.ValuationAt ? Forecast.ProjectionAt(snapshot) : null;
    internal static MarketDataException Invalid() => new("assessment_price_source", "Retain independent exact assessment and forecast sources at the same explicit publication coordinate.");
}
