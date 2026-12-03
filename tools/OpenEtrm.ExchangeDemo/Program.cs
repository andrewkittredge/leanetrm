using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;

if (args is not (["cme" or "ice" or "both", "original" or "corrected" or "both"]))
{
    Console.Error.WriteLine("Usage: OpenEtrm.ExchangeDemo <cme|ice|both> <original|corrected|both>");
    return 2;
}

var venues = new[] { SyntheticScenarioVenue.Cme, SyntheticScenarioVenue.Ice }
    .Where(v => args[0] == "both" || args[0].Equals(v.ToString(), StringComparison.OrdinalIgnoreCase));
DateTimeOffset[] cutoffs = args[1] switch
{
    "original" => [SyntheticScenarioMarginDemo.OriginalCutoffUtc],
    "corrected" => [SyntheticScenarioMarginDemo.CorrectedCutoffUtc],
    _ => [SyntheticScenarioMarginDemo.OriginalCutoffUtc, SyntheticScenarioMarginDemo.CorrectedCutoffUtc]
};

var reports = new List<object>();
try
{
    foreach (var venue in venues)
    foreach (var cutoff in cutoffs)
    {
        var result = await SyntheticScenarioMarginDemo.RunAsync(venue, cutoff, CancellationToken.None);
        var s = result.Settlement;
        var r = result.Receipt;
        reports.Add(new
        {
            exchange = $"Synthetic {venue.ToString().ToUpperInvariant()}",
            provenance = r.ResultKind.ToString(),
            isOfficialClearingStatement = r.IsOfficialClearingStatement,
            businessDate = s.BusinessDate,
            knowledgeCutoffUtc = ConnectorValidation.FormatUtc(cutoff),
            settlement = new
            {
                provider = s.ProviderCode,
                exchange = s.ExchangeCode,
                contract = s.ContractCode,
                revision = s.RevisionNumber,
                role = s.Role.ToString(),
                publicationState = s.PublicationState.ToString(),
                price = s.Price.ToString(),
                currency = s.CurrencyCode
            },
            signedLots = result.Request.Positions.Select(p => p.NetLots.ToString()),
            margin = new
            {
                adapterId = r.AdapterId,
                methodFamily = r.MethodFamily.ToString(),
                methodVersion = r.MethodVersion,
                parameterSetVersion = r.ParameterSetVersion,
                softwareVersion = r.SoftwareVersion,
                initialMargin = r.InitialMargin.ToExactString(),
                currency = r.CalculationCurrency.Code,
                summary = r.Components.Last().Explanation,
                inputSha256 = r.InputSha256,
                outputSha256 = r.OutputSha256
            }
        });
    }
}
catch (MarketDataException error)
{
    Console.Error.WriteLine($"{error.Code}: {error.Message}");
    return 1;
}

Console.WriteLine(JsonSerializer.Serialize(reports, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }));
return 0;
