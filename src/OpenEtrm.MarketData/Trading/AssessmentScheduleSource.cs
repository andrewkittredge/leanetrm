using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Trading;

public static class AssessmentScheduleSource
{
    public const string Operation = "assessment_price";
    public static ImmutableSortedDictionary<string, string> Parameters(AssessmentPriceLookup lookup) =>
        ContractObservationScheduleSource.Parameters(lookup.Assessment).SetItem("implementation", AssessmentPriceLookup.Implementation);
    internal static void Require(ScheduleDefinitionRow row)
    {
        if (row.Parameters["implementation"] != AssessmentPriceLookup.Implementation || row.Parameters["expiryPolicy"] != ContractObservationExpiry.RequireLive.ToString())
            throw AssessmentPriceLookup.Invalid();
        ContractObservationScheduleSource.Require(Underlying(row));
    }
    private static ScheduleDefinitionRow Underlying(ScheduleDefinitionRow row) => row with
    {
        Operation = ContractObservationScheduleSource.Operation,
        Parameters = row.Parameters.SetItem("implementation", ContractObservationLookup.SupportedImplementation)
    };
    public static AssessmentPriceLookup Read(ScheduleDefinitionRow row, IEnumerable<ScheduleDefinitionBinding> bindings,
        MarketContract assessment, MarketContract forecast, QuoteSpecification quote)
    {
        if (row.Operation != Operation) throw AssessmentPriceLookup.Invalid();
        Require(row);
        var ports = bindings.ToDictionary(b => b.Port);
        ContractObservationLookup ReadOne(MarketContract contract, string prefix) => ContractObservationScheduleSource.Read(Underlying(row),
            [ports[prefix + "market"] with { Port = "market" }, ports["quote"], ports[prefix + "settlement"] with { Port = "settlement" }], contract, quote);
        return new(ReadOne(assessment, ""), ReadOne(forecast, "forecast_"), AssessmentPriceLookup.Implementation);
    }
    public static bool Matches(BookedSideInstruction instruction, AssessmentPriceLookup lookup) =>
        Read(instruction.Output, instruction.Bindings, lookup.Assessment.Contract, lookup.Forecast.Contract, lookup.Assessment.Quote) == lookup;
}
