using System.Collections.Immutable;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Calculation;

namespace OpenEtrm.MarketData.Risk;

public sealed record ConnectedRiskScenario(string Id, string Label, ImmutableArray<CurveShift> Shifts)
{
    // An authorized multi-market operation explicitly projects an unaffected partition.
    public bool Unchanged { get; init; }
    public ClockChange? Clock { get; init; }
    public ImmutableArray<VolatilityShift> Volatility { get; init; } = [];
}
public sealed record ConnectedRiskScenarioSet(string Id, string Version, string Convention, ImmutableArray<ConnectedRiskScenario> Scenarios)
{
    public const string Independent = "independent_joint_absolute_curve_scenarios_v1";
}
public sealed record ExactScenarioValues(ExactMoney Base, ExactMoney Value, ExactMoney Pnl, ExactMoney Loss);
public sealed record ScenarioBookValue(Guid BookId, ExactScenarioValues Values)
{
    public int BaseUnassessedDays { get; init; }
    public int UnassessedDays { get; init; }
    public bool Incomplete => BaseUnassessedDays != 0 || UnassessedDays != 0;
}
public sealed record ScenarioPositionValue(Guid TradeId, Guid BindingId, Guid BookId, Guid ValuationId, ExactScenarioValues Values)
{
    public AccountingOwnerKey Owner { get; init; } = new(AccountingOwnerKind.Trade, TradeId);
    public int BaseUnassessedDays { get; init; }
    public int UnassessedDays { get; init; }
    public bool Incomplete => BaseUnassessedDays != 0 || UnassessedDays != 0;
    public ImmutableArray<MissingDayAssessment> BaseMissingAssessments { get; init; } = [];
    public ImmutableArray<MissingDayAssessment> MissingAssessments { get; init; } = [];
    public SwingQuantityRightValue? BaseQuantitySwing { get; init; }
    public SwingQuantityRightValue? QuantitySwing { get; init; }
    public ImmutableArray<ExerciseGroupValue> BaseGroups { get; init; } = [];
    public ImmutableArray<ExerciseGroupValue> Groups { get; init; } = [];
}
public sealed record ConnectedScenarioGroupValue(int Group, ImmutableArray<ScenarioBookValue> Totals,
    ImmutableArray<ScenarioPositionValue> Positions, int UnitPricerCalls, int ReusedUnitValues);
public sealed record ConnectedRiskScenarioResult(string Id, ConnectedScenarioReceipt Scenario,
    ImmutableArray<ConnectedScenarioGroupValue> Groups, GraphWork GraphWork);
public sealed record ConnectedScenarioBaseGroup(ValuationMeasure Measure, ImmutableArray<UnitPricingContract> Contracts,
    ImmutableArray<BookCurrencyValue> Values, ImmutableArray<ExactRiskPositionValue> Positions,
    ImmutableArray<BookValueMeasures> Measures, ConnectedRiskWork Work);
public sealed record ConnectedScenarioRiskRun(Guid SnapshotId, string NumericalPolicy, RiskDetail Detail,
    ConnectedRiskScenarioSet Set, ConnectedScenarioReceipt BaseScenario, ImmutableArray<ConnectedScenarioReceipt> BaseLayers, ImmutableArray<ConnectedScenarioBaseGroup> Groups,
    ImmutableArray<ConnectedRiskScenarioResult> Scenarios, ConnectedRiskWork Work, GraphWork GraphWork);

public static partial class RiskEngine
{
    public const int MaxJointScenarios = 512, MaxJointScenarioShifts = 64, MaxJointResultValues = 250000;
    public static long ScenarioResultWidth(PreparedConnectedPortfolioRisk prepared, RiskDetail detail)
    {
        if (prepared is null || !Enum.IsDefined(detail)) throw Error("risk_contract", "Supply the prepared portfolio and explicit result detail.");
        return prepared.Portfolios.Sum(p => (long)p.Positions.Select(position => (position.BookId, position.FixedBasis.Currency)).Distinct().Count() +
            (detail == RiskDetail.Holdings ? p.Positions.Length : 0));
    }

    // A complete run is returned only after every sibling has succeeded. Results
    // retain resolved replay evidence, never per-scenario graph/pricing sessions.
    public static ConnectedScenarioRiskRun CalculateScenarios(PreparedConnectedPortfolioRisk prepared,
        ConnectedRiskScenarioSet set, string numericalPolicy, CancellationToken cancellation = default, RiskDetail detail = RiskDetail.Books)
        => CalculateScenarioSet(prepared, set, numericalPolicy, cancellation, detail, MaxJointScenarios, MaxJointScenarioShifts);

    // Statistical admission owns the complete captured row/column matrix. This
    // entry shares ordinary PV execution without widening named-scenario commands.
    public static ConnectedScenarioRiskRun CalculateHistoricalScenarios(PreparedConnectedPortfolioRisk prepared,
        ConnectedRiskScenarioSet set, string numericalPolicy, CancellationToken cancellation = default, RiskDetail detail = RiskDetail.Holdings)
    {
        cancellation.ThrowIfCancellationRequested();
        if (set is null || set.Version != HistoricalRiskPolicy.Version1 || set.Id is null || set.Id.Length != 64 || !set.Id.All(char.IsAsciiHexDigitLower))
            throw Error("risk_historical_policy", "Historical repricing requires the exact captured manifest identity and selected historical implementation.");
        return CalculateScenarioSet(prepared, set, numericalPolicy, cancellation, detail, HistoricalRisk.MaximumSamples, HistoricalRisk.MaximumFactors);
    }

    public static ConnectedScenarioRiskRun CalculateMonteCarloScenarios(PreparedConnectedPortfolioRisk prepared,
        ConnectedRiskScenarioSet set, string numericalPolicy, CancellationToken cancellation = default, RiskDetail detail = RiskDetail.Holdings)
    {
        cancellation.ThrowIfCancellationRequested();
        if (set is null || set.Version != MonteCarloRiskPolicy.Version1 || set.Id is null || set.Id.Length != 64 || !set.Id.All(char.IsAsciiHexDigitLower))
            throw Error("risk_monte_carlo_policy", "Monte Carlo repricing requires its captured study identity and selected implementation.");
        return CalculateScenarioSet(prepared, set, numericalPolicy, cancellation, detail, MonteCarloRisk.MaximumPaths, MonteCarloRisk.MaximumFactors);
    }

    private static ConnectedScenarioRiskRun CalculateScenarioSet(PreparedConnectedPortfolioRisk prepared,
        ConnectedRiskScenarioSet set, string numericalPolicy, CancellationToken cancellation, RiskDetail detail, int maximumScenarios, int maximumShifts)
    {
        cancellation.ThrowIfCancellationRequested();
        if (prepared is null) throw Error("instrument_context", "Supply the exact prepared connected portfolio.");
        if (numericalPolicy != ExactNumericalPolicy) throw Error("risk_policy", "Select exact rational portfolio repricing explicitly.");
        if (!Enum.IsDefined(detail)) throw Error("risk_detail", "Choose holding details or book totals explicitly.");
        if (set is null || !ScenarioName(set.Id) || !ScenarioName(set.Version) || set.Convention != ConnectedRiskScenarioSet.Independent ||
            set.Scenarios.IsDefaultOrEmpty || set.Scenarios.Length > maximumScenarios ||
            set.Scenarios.Any(s => s is null || !ScenarioName(s.Id) || string.IsNullOrWhiteSpace(s.Label) || s.Label.Length > 160 ||
                s.Shifts.IsDefault || s.Volatility.IsDefault || (s.Shifts.IsEmpty && s.Clock is null && s.Volatility.IsEmpty) != s.Unchanged || s.Shifts.Length + s.Volatility.Length > maximumShifts) ||
            set.Scenarios.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != set.Scenarios.Length)
            throw Error("risk_scenarios", $"Supply one to {maximumScenarios} distinct independent scenarios, each with at most {maximumShifts} explicit shifts or an unchanged projection.");
        var width = ScenarioResultWidth(prepared, detail);
        if (width * (1 + set.Scenarios.Length) > MaxJointResultValues)
            throw Error("risk_scenario_capacity", "The selected scenario/detail matrix exceeds 250000 retained base and scenario value tuples; reduce the scenario set or select book detail.");
        var calculation = new PortfolioRiskCalculation(prepared.Market, prepared.Portfolios, prepared.Contracts, detail, cancellation);
        var results = ImmutableArray.CreateBuilder<ConnectedRiskScenarioResult>(set.Scenarios.Length);
        var graph = default(GraphWork);
        foreach (var sample in set.Scenarios)
        {
            cancellation.ThrowIfCancellationRequested();
            // Every sample starts from the selected parent, never the last sample.
            var scenario = sample.Unchanged ? prepared.Scenario : prepared.Scenario.WithLayer(sample.Shifts, sample.Clock, sample.Volatility, cancellation);
            var valuation = prepared.Valuation.WithScenario(scenario);
            var market = ConnectedValuation.WithScenario(prepared.Market, valuation,
                prepared.IntervalBasis?.BindConnected(valuation, prepared.Bindings, cancellation));
            market.RequireInputs(prepared.Contracts.SelectMany(g => g));
            var values = calculation.Evaluate(market, cancellation);
            var groups = prepared.Portfolios.Select((portfolio, n) =>
            {
                var basis = calculation.Bases[n];
                var shocked = values[n];
                var books = basis.Totals.Select((book, i) =>
                    new ScenarioBookValue(book.BookId, ScenarioValues(book.Value, shocked.Totals[i].Value))
                    { BaseUnassessedDays = book.UnassessedDays, UnassessedDays = shocked.Totals[i].UnassessedDays });
                ImmutableArray<ScenarioPositionValue> positions = detail == RiskDetail.Books ? [] :
                    [..portfolio.Positions.Select((p, i) => new ScenarioPositionValue(p.TradeId, p.BindingId, p.BookId, p.ValuationId,
                        ScenarioValues(basis.Positions[i], shocked.Positions[i]))
                    {
                        Owner = p.Owner, BaseUnassessedDays = basis.PositionUnassessedDays[i], UnassessedDays = shocked.PositionUnassessedDays[i],
                        BaseMissingAssessments = basis.MissingAssessments(i), MissingAssessments = shocked.MissingAssessments(i),
                        BaseQuantitySwing = basis.PositionQuantitySwings[i], QuantitySwing = shocked.PositionQuantitySwings[i],
                        BaseGroups = basis.PositionGroupValues[i], Groups = shocked.PositionGroupValues[i]
                    })];
                return new ConnectedScenarioGroupValue(n, [.. books], positions, shocked.UnitValuations, prepared.Contracts[n].Length - shocked.UnitValuations);
            }).ToImmutableArray();
            var work = sample.Unchanged ? default : scenario.Work; graph = AddGraphWork(graph, work);
            results.Add(new(sample.Id, Receipt(scenario), groups, work));
        }
        var preparation = 0;
        var layers = new List<ConnectedScenarioReceipt>();
        for (var current = prepared.Scenario; current is not null; current = current.Parent)
        {
            graph = AddGraphWork(graph, current.Work); layers.Add(Receipt(current));
            if (current.Parent is not null) preparation++;
        }
        layers.Reverse();
        var bases = prepared.Portfolios.Select((p, n) => new ConnectedScenarioBaseGroup(p.Setup.Measure, prepared.Contracts[n], calculation.Bases[n].Totals,
            BasePositions(p, calculation.Bases[n], detail), calculation.Bases[n].BaseMeasures, ConnectedWork(prepared, calculation, 1 + set.Scenarios.Length, preparation, [n]))).ToImmutableArray();
        cancellation.ThrowIfCancellationRequested();
        return new(prepared.Valuation.Snapshot.Id, numericalPolicy, detail, set, Receipt(prepared.Scenario), [.. layers], bases, results.MoveToImmutable(),
            ConnectedWork(prepared, calculation, 1 + set.Scenarios.Length, preparation, Enumerable.Range(0, prepared.Portfolios.Length)), graph);
    }
    private static ExactScenarioValues ScenarioValues(ExactMoney basis, ExactMoney value) => new(basis, value, value.Subtract(basis), basis.Subtract(value));
    private static bool ScenarioName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128;
}
