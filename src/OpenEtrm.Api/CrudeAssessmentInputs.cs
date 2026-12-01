using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Crude;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeAssessmentSourceInput(string Curve, Guid ContractId, Guid SeriesId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeAssessmentForecastInput(string Day, CrudeAssessmentSourceInput Source);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeAssessmentInput(string PricingMonth, ReferenceKey PublicationClock, string PublicationTime,
    CrudeAssessmentSourceInput Assessment, ImmutableArray<CrudeAssessmentForecastInput> Forecasts,
    string Differential, string ProvisionalPrice, string ProvisionalDueAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeAssessmentDatesRequest(FuturesReadRequest Context, Guid DefinitionRevisionId, string PricingMonth,
    ReferenceKey PublicationClock, string PublicationTime, SideCalendarPolicyInput CalendarPolicy, Guid? CrudeSetupId = null);

internal static class CrudeAssessmentInputs
{
    internal static CrudeAssessmentSide Resolve(PreviewData data, PhysicalCrudeWriteRequest body, PhysicalCrudeSide delivery)
    {
        var input = body.Assessment ?? throw Invalid("Select the complete monthly assessment contract.");
        if (body.FixedPrice is not null || body.Direction != "receive" || body.ConsiderationDirection != "pay" ||
            input.Forecasts.IsDefaultOrEmpty || input.Forecasts.Any(f => f is null || f.Source is null))
            throw Invalid("An indexed purchase requires its named month, exact publication clock, complete forecast mapping and independently signed prices.");
        var month = Month(input.PricingMonth);
        var publication = Publication(data, input.PublicationClock, input.PublicationTime);
        var policy = SideCalendarPolicies.Resolve(data, body.ConsiderationCalendarPolicy);
        var days = EligibleDates(policy, month);
        if (!input.Forecasts.Select(f => f.Day).SequenceEqual(days.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))))
            throw Invalid("Select one explicit forecast source for every eligible date in the captured pricing-month calendar, in order.");
        var lookups = days.Select((day, n) =>
        {
            var at = publication.At(day);
            var observation = new ContractObservation(n, day, day.AddDays(1), at);
            return new AssessmentPriceLookup(Source(data, input.Assessment, observation), Source(data, input.Forecasts[n].Source, observation), AssessmentPriceLookup.Implementation);
        }).ToImmutableArray();
        var quote = lookups[0].Assessment.Quote;
        if (PriceUnit.FromQuote(quote) != PriceUnit.FromQuote(delivery.Assignment.Quote))
            throw Invalid("The assessment and physical mark must use the same exact quantity, currency and unit multiplier.");
        return new(Guid.NewGuid(), quote, month, publication, lookups,
            new(ExactDecimal.Parse(input.Differential), quote), delivery.DeliveryFrom, delivery.DeliveryTo,
            new(ExactDecimal.Parse(input.ProvisionalPrice), quote), TradingInstant.Parse(input.ProvisionalDueAt, "crude_assessment_input"),
            TradingInstant.Parse(body.PaymentAt!, "crude_assessment_input"), policy);
    }

    internal static object Dates(PreviewData data, CrudeAssessmentDatesRequest input)
    {
        if (input.DefinitionRevisionId != data.DefinitionRevision.RevisionId)
            throw Invalid("Select the exact resolved market definition revision.");
        var month = Month(input.PricingMonth);
        var publication = Publication(data, input.PublicationClock, input.PublicationTime);
        var policy = SideCalendarPolicies.Resolve(data, input.CalendarPolicy);
        policy.RequirePurposes(true, true, true);
        return new
        {
            observations = EligibleDates(policy, month).Select((day, ordinal) => new { day, ordinal, fixingAt = publication.At(day) }),
            clock = input.PublicationClock,
            publication.Fingerprint
        };
    }

    private static DateOnly Month(string input) => DateOnly.TryParseExact(input, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
        && month.Day == 1 && month.Year is >= 2000 and < 2100 ? month : throw Invalid("Enter the first date of one supported pricing month.");
    private static AssessmentPublicationTime Publication(PreviewData data, ReferenceKey reference, string input)
    {
        if (reference.Revision != data.ReferenceRevision || !TimeOnly.TryParseExact(input, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw Invalid("Select the exact published clock and an explicit HH:mm publication time.");
        var clock = PublishedClocks.Resolve(data, reference.Code);
        return new(reference, clock.Rules, clock.Fingerprint, time);
    }
    private static DateOnly[] EligibleDates(SideCalendarPolicy policy, DateOnly month)
    {
        var calendar = policy.For(CalendarPurpose.Observation);
        calendar.RequireCoverage(month, month.AddMonths(1));
        var dates = calendar.BusinessDays.Dates.Where(day => day >= month && day < month.AddMonths(1)).ToArray();
        if (dates.Length == 0) throw Invalid("The selected month must contain at least one eligible publication date.");
        return dates;
    }

    private static ContractObservationLookup Source(PreviewData data, CrudeAssessmentSourceInput input, ContractObservation observation)
    {
        if (input is null || input.ContractId == Guid.Empty || input.SeriesId == Guid.Empty) throw Invalid("Select an exact qualified source.");
        var curve = One(data.DefinitionRows("curves", "code", input.Curve));
        var contract = One(data.Contracts.Where(c => c.Key.Id == input.ContractId));
        var quote = One(data.Quotes.Where(q => q.Key.Code == curve.Text("quote_code")));
        var role = curve.OptionalText("direct_role") is { } code ? PreviewData.ParseRole(code) : throw Invalid("Select an explicitly qualified direct observation source.");
        var lookup = new ContractObservationLookup(new(new(data.DefinitionRevision, input.Curve), contract.Key), contract, quote, observation,
            observation.FixingAt, new(data.ReferenceRevision, curve.Text("direct_source_code")), new(data.DefinitionRevision, input.SeriesId), role,
            ContractObservationExpiry.RequireLive, ContractObservationLookup.SupportedImplementation);
        BookedScheduleLookups.RequireContract(data, lookup);
        return lookup;
    }

    internal static object Catalog(PreviewData data) => new
    {
        sources = data.Definitions["curves"].Where(c => c.Text("rule") == "direct" && c.OptionalText("direct_role") is "trader_mark" or "daily_settlement")
            .SelectMany(curve => data.Contracts.Where(contract => contract.Kind == ContractKind.Forward && contract.Interval is null && data.HasCurveMember(curve.Text("code"), contract.Key.Id))
                .SelectMany(contract => data.Definitions["series"].Where(series => series.OptionalId("contract_id") == contract.Key.Id && series.OptionalText("quote_code") == curve.Text("quote_code"))
                    .Select(series => new
                    {
                        curve = curve.Text("code"),
                        name = curve.Text("name"),
                        contractId = contract.Key.Id,
                        seriesId = series.Id("id"),
                        contract.DeliveryFrom,
                        contract.DeliveryTo,
                        contract.Expiry,
                        quote = curve.Text("quote_code"),
                        source = curve.Text("direct_source_code"),
                        role = curve.Text("direct_role")
                    }))).ToArray(),
        clocks = data.References["clock_rules"]
            .Where(c => data.References.GetValueOrDefault("clock_captures", []).Any(capture => capture.Text("clock_code") == c.Text("code")))
            .Select(c =>
            {
                // Old reference revisions may have rules without published captures.
                // Missing captures are unavailable; malformed published ones still refuse.
                var code = c.Text("code");
                _ = PublishedClocks.Resolve(data, code);
                return new { reference = new ReferenceKey(data.ReferenceRevision, code), name = code };
            }).ToArray()
    };
    private static T One<T>(IEnumerable<T> source)
    {
        var found = source.Take(2).ToArray();
        return found.Length == 1 ? found[0] : throw Invalid("The exact selected source is unavailable or ambiguous.");
    }
    private static MarketDataException Invalid(string message) => new("crude_assessment_input", message);
}
