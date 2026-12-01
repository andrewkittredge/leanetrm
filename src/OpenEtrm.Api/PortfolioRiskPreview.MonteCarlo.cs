using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PortfolioMonteCarloRequest(PortfolioHistoryRequest History, MonteCarloRiskPolicy Policy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] ImmutableArray<CurveRiskAxisRequest> Factors = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PcaHybridPolicy? Analysis = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HybridMonteCarloPolicy? Hybrid = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubmitMonteCarloRiskJob(Guid RequestId, PortfolioMonteCarloRequest Request);

public sealed partial class PortfolioRiskPreview
{
    internal static int MonteCarloPathCapacity(long width, long rows, long nodes, int factors, int extraScenarios = 0)
    {
        var capacity = (long)MonteCarloRisk.MaximumPaths;
        if (width > 0) capacity = Math.Min(capacity, RiskEngine.MaxJointResultValues / width - 1 - extraScenarios);
        if (rows > 0) capacity = Math.Min(capacity, CloseRiskAdmission.MaximumRowScenarios / rows - 1 - extraScenarios);
        if (nodes > 0) capacity = Math.Min(capacity, PortfolioJointCalculation.MaximumOptionTreeNodes / nodes - 1 - extraScenarios);
        if (factors > 0) capacity = Math.Min(capacity, MonteCarloRisk.MaximumShockValues / factors);
        return (int)Math.Max(0, capacity);
    }
    private static object MonteCarloCapabilities(PortfolioValuation.Prepared portfolio)
    {
        var width = portfolio.Markets.Sum(m => RiskEngine.ScenarioResultWidth(m.Connected, RiskDetail.Holdings));
        var nodes = portfolio.Options?.Bindings.Values.Where(b => b.Receipt.Mode == OpenEtrm.MarketData.Trading.FuturesOptionPricing.SolvedMode)
            .Sum(b => checked((long)b.Policy.Steps * (b.Policy.Steps + 1) / 2)) ?? 0;
        var capacity = MonteCarloPathCapacity(width, portfolio.PpaRows, nodes, portfolio.Factors.Length);
        var analysisCapacities = Enumerable.Range(1, Math.Min(PcaHybridRisk.MaximumComponents, portfolio.Factors.Length)).Select(k => new
        {
            components = k,
            scopeMaxPaths = MonteCarloPathCapacity(width, portfolio.PpaRows, nodes, portfolio.Factors.Length, 1 + PcaHybridRisk.FittingScenarios(portfolio.Factors.Length, k))
        }).ToArray();
        var desiredComponents = Math.Min(3, portfolio.Factors.Length);
        var startingComponents = analysisCapacities.Where(c => c.components <= desiredComponents && c.scopeMaxPaths >= 2).Select(c => c.components).DefaultIfEmpty(desiredComponents).Max();
        return new
        {
            profile = MonteCarloProfile(false),
            defaults = new { confidence = "0.99", paths = Math.Max(2, Math.Min(4096, capacity)), seed = "1", drift = ParametricRiskPolicy.Zero },
            drifts = new { zero = ParametricRiskPolicy.Zero, sample = ParametricRiskPolicy.Mean },
            limits = new
            {
                maxFactors = MonteCarloRisk.MaximumFactors,
                maxPaths = MonteCarloRisk.MaximumPaths,
                scopeMaxPaths = capacity,
                maxShockValues = MonteCarloRisk.MaximumShockValues,
                maxProducts = ParametricRisk.MaximumProducts,
                maxExposures = HistoricalRisk.MaximumExposures,
                maxResultValues = HistoricalRisk.MaximumValues
            },
            analysis = new
            {
                profile = new
                {
                    convention = PcaHybridPolicy.Version1,
                    numericalPolicy = PcaHybridPolicy.Decomposition,
                    scalingPolicy = PcaHybridPolicy.Scaling,
                    residualPolicy = PcaHybridPolicy.Residual,
                    valuationPolicy = PcaHybridPolicy.Qualification,
                    directionPolicy = PcaHybridPolicy.Directions
                },
                defaults = new { retainedComponents = startingComponents, tradingTicks = 1, stabilityRelative = "0.0001", lossAbsolute = "0", lossRelative = "0.001" },
                fallbackValuationPolicy = PcaHybridPolicy.FallbackQualification,
                capacities = analysisCapacities
            },
            hybrid = HybridCapabilities(portfolio, width, nodes)
        };
    }
    internal static PortfolioRiskRequest MonteCarloRequest(PortfolioMonteCarloRequest body)
    {
        if (body?.History?.Scope?.Context is not { } context) throw new MarketDataException("risk_monte_carlo_scope", "Choose the captured history and retained holdings.");
        return new(context, body.History.Scope.BookIds, body.History.Scope.PortfolioIds, [], Convention, RiskEngine.ExactNumericalPolicy,
            body.History.PricingPolicy, "holdings", [], body.History.Scope.TradeIds, MonteCarlo: body);
    }
    internal static void ValidateMonteCarlo(PortfolioRiskRequest outer, PortfolioMonteCarloRequest body)
    {
        MonteCarloRisk.ValidatePolicy(body.Policy);
        if (body.Analysis is { } analysis) PcaHybridRisk.ValidatePolicy(analysis);
        if (body.Hybrid is { } execution)
            HybridMonteCarloRisk.Validate(execution, body.Policy, body.Analysis!);
        else if (body.Policy.Convention != MonteCarloRiskPolicy.Version1 || body.Analysis is { } selected && selected.ValuationPolicy is not (PcaHybridPolicy.Qualification or PcaHybridPolicy.FallbackQualification))
            throw new MarketDataException("risk_hybrid_policy", "Select the complete explicit hybrid execution policy; every-path reference analysis uses its own qualification contract.");
        if (body.History?.Scope?.Context is not { } context || context != outer.Context || body.History.ExpectedManifestId?.Length != 64 ||
            JsonSerializer.Serialize(body.History.PricingPolicy, RiskJobs.Json) != JsonSerializer.Serialize(outer.PricingPolicy, RiskJobs.Json) ||
            outer.Parametric is not null || outer.Historical is not null || outer.Joint is not null || outer.Detail != "holdings" ||
            outer.Bumps.IsDefault || !outer.Bumps.IsEmpty || outer.Stress.IsDefault || !outer.Stress.IsEmpty ||
            !body.Factors.IsDefault && (body.Factors.Length is < 1 or > MonteCarloRisk.MaximumFactors || body.Factors.Any(f => f is null)) ||
            (outer.TradeIds is { } a ? string.Join(',', a.Order()) : null) != (body.History.Scope.TradeIds is { } b ? string.Join(',', b.Order()) : null))
            throw new MarketDataException("risk_monte_carlo_scope", "Monte Carlo requires one complete captured holdings scope and an exclusive unstressed full-PV method envelope.");
    }
    private static void RequireMonteCarloWork(PortfolioValuation.Prepared portfolio, AlignedFactorHistory history, PortfolioMonteCarloRequest request)
    {
        ParametricRisk.Admit(history.Columns.Length, history.Samples.Length);
        var holdings = HistoricalHoldings(portfolio);
        if (holdings.Length is < 1 or > HistoricalRisk.MaximumExposures || holdings.Distinct().Count() != holdings.Length)
            throw new MarketDataException("risk_monte_carlo_exposures", "The complete native holding set requires 1–4096 distinct identities.");
        if (request.Analysis is { } analysis) PcaHybridRisk.ValidatePolicy(analysis, history.Columns.Length);
        if (request.Hybrid is { } execution)
        {
            var fitting = request.Analysis!; var fallback = fitting.ValuationPolicy == PcaHybridPolicy.PanelFallbackQualification;
            var hybridWidth = portfolio.Markets.Sum(m => RiskEngine.ScenarioResultWidth(m.Connected, RiskDetail.Holdings));
            var hybridNodes = portfolio.Options?.Bindings.Values.Where(b => b.Receipt.Mode == OpenEtrm.MarketData.Trading.FuturesOptionPricing.SolvedMode)
                .Sum(b => checked((long)b.Policy.Steps * (b.Policy.Steps + 1) / 2)) ?? 0;
            var maximum = HybridPathCapacity(hybridWidth, portfolio.PpaRows, hybridNodes, history.Columns.Length, fitting.RetainedComponents, execution.ValidationPaths, fallback);
            if (request.Policy.Paths > maximum)
                throw new MarketDataException("risk_scenario_capacity", "The complete hybrid output, fitting, validation and selected fallback exceed this scope's work budget.");
            return;
        }
        var scenarios = history.Available && portfolio.Excluded.IsEmpty ? 1L + request.Policy.Paths +
            (request.Analysis is { } selected ? 1L + PcaHybridRisk.FittingScenarios(history.Columns.Length, selected.RetainedComponents) : 0) : 1;
        var width = portfolio.Markets.Sum(m => RiskEngine.ScenarioResultWidth(m.Connected, RiskDetail.Holdings));
        var rows = checked(portfolio.PpaRows * scenarios);
        var nodes = portfolio.Options?.Bindings.Values.Where(b => b.Receipt.Mode == OpenEtrm.MarketData.Trading.FuturesOptionPricing.SolvedMode)
            .Sum(b => checked((long)b.Policy.Steps * (b.Policy.Steps + 1) / 2 * scenarios)) ?? 0;
        RiskValuationAdmission.Require(rows, nodes, checked(width * scenarios), history.Columns.Length, 1);
    }
    private static PortfolioJointRisk.Resolved ResolveMonteCarlo(MonteCarloGeneration generation, ImmutableArray<PortfolioRiskAxis> axes, CancellationToken ct)
    {
        var samples = generation.Samples.Select(row =>
        {
            ct.ThrowIfCancellationRequested();
            return new PortfolioJointRisk.Sample(row.Id, "Simulation " + (row.Index + 1),
                [.. axes.Select((axis, i) => new PortfolioCurveShift(axis, row.Changes[i])).Where(s => s.Size != default)]);
        }).ToImmutableArray();
        var id = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { generation.HistoryId, generation.Policy }, RiskJobs.Json)));
        var set = new PortfolioScenarioSetRequest(id, MonteCarloRiskPolicy.Version1, ConnectedRiskScenarioSet.Independent,
            [.. samples.Select(row => new PortfolioScenarioRequest(row.Id, row.Label, [.. row.Shifts.Select(s => new CurveShiftRequest(s.Axis.Request, s.Size.ToString(), CurveShift.ParentAdditive))]))]);
        return new(new(PortfolioJointRiskRequest.Version1, set, null), samples, [], []);
    }
    private static object CalculateMonteCarlo(Prepared prepared, CancellationToken ct)
    {
        var spec = prepared.Request.MonteCarlo!; var history = prepared.History!; var generation = prepared.Simulation!;
        var eligible = generation.Available && prepared.Portfolio.Excluded.IsEmpty; var before = prepared.Portfolio.Options?.TreePrices ?? 0;
        var hybrid = eligible && spec.Hybrid is not null ? CalculateHybridMonteCarlo(prepared, ct) : null;
        var values = hybrid?.Values ?? (eligible ? EvaluateFullPvSamples(prepared, MonteCarloRiskPolicy.Version1, ct) :
            new FullPvSamples([], [], PortfolioValuation.Calculate(prepared.Portfolio, [], [], RiskDetail.Holdings, ct)));
        var result = hybrid?.Result ?? (eligible ? MonteCarloRisk.Calculate(generation, values.Exposures, values.Observations, ct) :
            new MonteCarloRiskReport(spec.Policy, history.Id, 0, [], [], false,
                [.. new[] { generation.Available ? null : "insufficient_common_history", prepared.Portfolio.Excluded.IsEmpty ? null : "incomplete_portfolio" }.OfType<string>()]));
        var analysis = eligible && spec.Hybrid is null && spec.Analysis is not null ? CalculatePcaHybrid(prepared, values, ct) : null;
        var report = JsonSerializer.SerializeToNode(PresentSensitivity(prepared with { Bumps = [] }, values.Nominal, before), RiskJobs.Json)!.AsObject(); report.Remove("factors");
        if (analysis?.AdditionalWork is { } extra) report["work"] = JsonSerializer.SerializeToNode(StatisticalWork(prepared.Portfolio, values.Nominal.Work, [values.Nominal.Work, extra], repeatedPreparation: false), RiskJobs.Json);
        if (hybrid is not null) report["work"] = JsonSerializer.SerializeToNode(StatisticalWork(prepared.Portfolio, hybrid.Work[0], hybrid.Work, repeatedPreparation: false), RiskJobs.Json);
        if (hybrid?.AttemptUnmetered == true) report["workAccounting"] = "completed_work_only_failed_hybrid_attempt_unmetered_v1";
        if (analysis?.AttemptUnmetered == true) report["workAccounting"] = "reference_only_failed_fitting_attempt_unmetered_v1";
        if (prepared.Portfolio.OptionWork is { } optionWork) report["optionWork"] = JsonSerializer.SerializeToNode(optionWork with { ScenarioTreePrices = prepared.Portfolio.Options!.TreePrices - before }, RiskJobs.Json);
        var markets = prepared.Portfolio.Markets.Select(m => m.Data).ToImmutableArray();
        var evidence = prepared.Portfolio.Positions.ToDictionary(p => (p.Owner, p.BindingId));
        var studyId = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            prepared.Portfolio.Context,
            prepared.Portfolio.SnapshotId,
            prepared.Portfolio.Policy,
            prepared.Portfolio.Positions,
            prepared.Portfolio.ConnectedMarkets,
            prepared.Portfolio.OptionCalibrations,
            history.Id,
            simulationPolicy = spec.Policy
        }, RiskJobs.Json)));
        if (spec.Analysis is not null) studyId = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { referenceStudy = studyId, analysisPolicy = spec.Analysis }, RiskJobs.Json)));
        if (spec.Hybrid is not null) studyId = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { analysisStudy = studyId, hybridPolicy = spec.Hybrid }, RiskJobs.Json)));
        report["monteCarlo"] = JsonSerializer.SerializeToNode(new
        {
            studyId,
            request = spec,
            history,
            generation,
            result,
            factors = history.Columns.Select((c, i) => new { c.Id, factor = Factor(markets, prepared.HistoricalAxes[i]) }),
            books = prepared.Books.Where(b => prepared.BookIds.Contains(b.Id("id"))).Select(b => new { id = b.Id("id"), name = b.Text("name") }),
            exposures = values.Exposures.Select(e => new
            {
                e.Id,
                e.Owner,
                e.BookId,
                e.TradeId,
                e.BindingId,
                e.Measure,
                e.Currency,
                e.BaseValue,
                evidence[(e.Owner, e.BindingId)].TradeReference,
                evidence[(e.Owner, e.BindingId)].InstrumentReference,
                evidence[(e.Owner, e.BindingId)].InstrumentType
            }),
            partitions = result.Partitions.Select(p => new { p.Measure, measureLabel = MeasureLabel(p.Measure), currencyReference = p.Currency, currency = Currency(markets, p.Currency) }),
            matrix = MonteCarloMatrix(values)
        }, RiskJobs.Json);
        if (hybrid is not null) report["monteCarlo"]!.AsObject()["hybrid"] = hybrid.Report;
        if (analysis is not null) report["monteCarlo"]!.AsObject()["analysis"] = analysis.Report;
        if (!prepared.RetainedReport) RiskReportEncoding.RequireSize(report, 30_000_000, ct);
        ct.ThrowIfCancellationRequested(); return report;
    }
}
