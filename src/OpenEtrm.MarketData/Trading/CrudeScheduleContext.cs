using System.Collections.Immutable;
using OpenEtrm.MarketData.Crude;
using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Trading;

internal sealed record CrudeExecutionContext(ScheduleMarketSources Sources, CurveBuild Scenario);
public sealed partial class SideValuationContext
{
    internal CrudeExecutionContext? CrudeExecution { get; init; }
    public static SideValuationContext ForPhysicalCrude(CurveBuild basis, CurveBuild scenario, ISideDiscounting discounting,
        ImmutableArray<CrudeValuationAssignment> assignments, ImmutableArray<AssessmentPriceLookup> assessments = default)
    {
        var sources = ScheduleMarketSources.ForPhysicalCrude(basis, assignments, assessments);
        var context = new SideValuationContext(scenario, discounting) { CrudeExecution = new(sources, scenario) };
        return basis.Connected.ContractObservations is { } pricing ? context.WithContractObservations(pricing, scenario.Graph) : context;
    }
}
public sealed partial class ScheduleMarketSources
{
    private ImmutableArray<CrudeValuationAssignment> crudeAssignments = [];
    private ImmutableArray<AssessmentPriceLookup> assessmentLookups = [];
    public static ScheduleMarketSources ForPhysicalCrude(CurveBuild basis, ImmutableArray<CrudeValuationAssignment> assignments,
        ImmutableArray<AssessmentPriceLookup> assessments = default)
    {
        if (basis is null || assignments.IsDefaultOrEmpty || assignments.Any(a => a is null) ||
            assignments.Select(a => a.Key).Distinct().Count() != assignments.Length)
            throw Invalid("Crude sources require distinct exact grade/custody assignment definitions.");
        return new(basis.Graph.Plan.Context, basis, null, null, IntervalKnowledgePolicy.ResolvedCutoff, PendingActualsPolicy.RequireActuals,
            [.. assignments.Select(a => a.Lookup).Distinct()], [], basis.Connected.ContractObservations)
        { crudeAssignments = assignments, assessmentLookups = assessments.IsDefault ? [] : assessments };
    }
}
