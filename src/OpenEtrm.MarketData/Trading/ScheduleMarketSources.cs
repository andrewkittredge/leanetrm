using OpenEtrm.MarketData.CustomCurves;
using System.Collections.Immutable;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Gas;

namespace OpenEtrm.MarketData.Trading;

// An authorized operation supplies these immutable reads. No Side definition,
// schedule generator or replacement execution graph enters source resolution.
public sealed partial class ScheduleMarketSources
{
    internal string BaseScenarioId => basis.Pricing.ScenarioId;
    private readonly ResolvedCalculationContext context;
    private readonly CurveBuild basis;
    private readonly IntervalReferenceData? reference;
    private readonly IntervalReadData? read;
    private readonly PendingActualsPolicy pending;
    private readonly ImmutableArray<IndexPriceLookup> dated;
    private readonly ImmutableArray<PriceSettlementSelection> selections;
    private readonly VolumeContext? volumeContext;
    private readonly ContractObservationPricing? contractObservations;
    private readonly ImmutableArray<GasValuationAssignment> gasAssignments = [];

    public ScheduleMarketSources(ResolvedCalculationContext context, CurveBuild basis,
        IntervalReferenceData? reference, IntervalReadData? read, IntervalKnowledgePolicy knowledgePolicy,
        PendingActualsPolicy pending, ImmutableArray<IndexPriceLookup> dated, ImmutableArray<PriceSettlementSelection> selections,
        ImmutableArray<GasValuationAssignment> gasAssignments)
        : this(context, basis, reference, read, knowledgePolicy, pending, dated, selections)
    {
        if (gasAssignments.IsDefaultOrEmpty || gasAssignments.Any(a => a is null) ||
            gasAssignments.Select(a => (a.Key, a.From, a.To)).Distinct().Count() != gasAssignments.Length)
            throw Invalid("Gas sources require distinct qualified assignment definitions.");
        this.gasAssignments = gasAssignments;
    }

    public ScheduleMarketSources(ResolvedCalculationContext context, CurveBuild basis,
        IntervalReferenceData? reference, IntervalReadData? read, IntervalKnowledgePolicy knowledgePolicy,
        PendingActualsPolicy pending, ImmutableArray<IndexPriceLookup> dated, ImmutableArray<PriceSettlementSelection> selections, ContractObservationPricing? contractObservations = null)
    {
        if (context is null || basis is null || basis.Scenario.Depth != 0 || basis.Graph.Depth != 0 || !Enum.IsDefined(pending) || dated.IsDefault || selections.IsDefault ||
            dated.Any(value => value is null) || selections.Any(value => value is null) ||
            knowledgePolicy is not (IntervalKnowledgePolicy.ResolvedCutoff or IntervalKnowledgePolicy.ValuationInstant) ||
            knowledgePolicy == IntervalKnowledgePolicy.ValuationInstant && context.KnownAt != context.ValuationAt ||
            basis.Snapshot.Knowledge is not { } knowledge || knowledge.ContextId != context.ContextId || knowledge.KnownAt != context.KnownAt ||
            basis.Graph.Plan.Context != context || basis.Snapshot.ValuationAt != context.ValuationAt || basis.Snapshot.MarketCutoff != context.MarketAsOf ||
            (reference is null) != (read is null))
            throw Invalid("Source reads require one certified context, an unshocked base and explicit source policies.");
        if (reference is not null && (reference.Definitions != basis.Definitions ||
            reference.Assets.Any(pair => pair.Key != pair.Value.Key) || reference.Sources.Any(pair => pair.Key != pair.Value.Key) ||
            reference.Quantities.Any(pair => pair.Key != pair.Value.Key) || read!.Series.Any(pair => pair.Key != pair.Value.Id) || read.Curves.Any(pair => pair.Key != pair.Value.Key ||
            pair.Key.Revision != reference.Definitions || pair.Value.ValuationAt != context.ValuationAt || pair.Value.KnownAt != context.KnownAt)))
            throw Invalid("Native source definitions and prepared curves must retain the exact context coordinates.");
        this.context = context; this.basis = basis; this.reference = reference; this.read = read; this.pending = pending;
        this.dated = dated; this.selections = selections; this.contractObservations = contractObservations;
        if (reference is not null) volumeContext = new(reference.Definitions, reference.Reference, context.ValuationAt, context.KnownAt, pending);
    }

    public BookedSideEvaluation Evaluate(BookedSideProgram program, Guid sideId, CurveBuild scenario,
        ISideDiscounting discounting, CancellationToken cancellation = default, ValuedAttribute? nativePriceAttribute = null, DeliveryCoverage? coverage = null)
        => Evaluate((program ?? throw Invalid("Select an explicit stored Side program.")).Inputs(context, cancellation, coverage), sideId, scenario, discounting,
            ImmutableDictionary<ScheduleInputAddress, ScheduleInputValue<ScheduleValueColumn>>.Empty, cancellation, nativePriceAttribute);

    internal BookedSideEvaluation EvaluateCashExercise(BookedSideProgram program, Guid sideId, CurveBuild scenario,
        ISideDiscounting discounting, CancellationToken cancellation) =>
        Evaluate(program.CashExerciseInputs(context, cancellation), sideId, scenario, discounting,
            ImmutableDictionary<ScheduleInputAddress, ScheduleInputValue<ScheduleValueColumn>>.Empty, cancellation);

    // Input ports receive values only. This adapter never resolves another Side.
    public BookedSideEvaluation Evaluate(ScheduleInputDemandSet demand, Guid sideId, CurveBuild scenario,
        ISideDiscounting discounting, IReadOnlyDictionary<ScheduleInputAddress, ScheduleInputValue<ScheduleValueColumn>> ports,
        CancellationToken cancellation = default, ValuedAttribute? nativePriceAttribute = null)
    {
        if (demand is null || demand.Context != context || sideId == Guid.Empty || scenario is null || discounting is null || ports is null ||
            scenario.Graph.Plan.Context != context || !ReferenceEquals(scenario.Graph.Plan, basis.Graph.Plan) ||
            !ReferenceEquals(scenario.PricingBindings, basis.PricingBindings) || !ReferenceEquals(scenario.Model, basis.Model) || !scenario.Snapshot.HasSameInputs(basis.Snapshot))
            throw Invalid("Execution requires the same selected model, snapshot and explicit discount provider.");
        var program = demand.Program;
        var availabilityPayments = program.Document.Instructions.Where(i => i.Output.Operation == "price_application" && i.Output.Parameters.GetValueOrDefault("mapping") == FloatingSide.DeliveryIndexImplementation).Select(i => i.Output.PaymentOrdinal).ToHashSet();
        var baseId = basis.Pricing.ScenarioId; var scenarioId = scenario.Pricing.ScenarioId;
        var evidence = ImmutableDictionary.CreateBuilder<ScheduleSourceCell, ScheduleSourceEvidence>();
        var inputs = new Dictionary<ScheduleInputAddress, ScheduleInputValue<ScheduleValueColumn>>();
        var requiredPorts = new Dictionary<ScheduleInputAddress, (ScheduleDefinitionRow Row, ImmutableArray<ScheduleInputLanes> Uses, ScheduleInputLanes Lanes)>();
        foreach (var source in demand.Sources)
        {
            var instruction = program.Document.Instructions[source.Instruction];
            if (!instruction.Bindings.Any(binding => binding.Kind == "sibling_quantity")) continue;
            foreach (var lane in new[] { ScheduleInputLanes.Base, ScheduleInputLanes.Scenario })
            {
                var selected = baseId == scenarioId ? ScheduleInputLanes.Base | ScheduleInputLanes.Scenario : lane;
                if (source.Uses.Any(use => (use & selected) != 0))
                    requiredPorts[new(source.Instruction, lane == ScheduleInputLanes.Base ? baseId : scenarioId)] = (instruction.Output, source.Uses, selected);
            }
        }
        if (!requiredPorts.Keys.ToHashSet().SetEquals(ports.Keys))
            throw new MarketDataException("side_input_port", "The instrument must supply exactly the demanded typed input columns.");
        foreach (var (address, required) in requiredPorts)
        {
            var supplied = ports[address];
            if (supplied is null || supplied.Context != context || supplied.ScenarioId != address.ScenarioId || supplied.Value is null)
                throw new MarketDataException("side_input_port", "An input port must belong to the exact context and scenario.");
            supplied.Value.Require(required.Row, required.Uses.Length, required.Uses, required.Lanes, cancellation);
        }
        var needsNativePrices = demand.Sources.Any(source => program.Document.Instructions[source.Instruction].Output is { Operation: "price_lookup", Grid: not null });
        var baseResolver = !needsNativePrices || read is null ? null : new IntervalPriceResolver(basis, read.Curves);
        var scenarioResolver = ReferenceEquals(scenario, basis) ? baseResolver : !needsNativePrices || read is null ? null : new IntervalPriceResolver(scenario, read.Curves, baseResolver);
        var currency = program.Document.Instructions[program.Document.Roots.Single(root => root.Name == "pv").Row].Output.Currency!.Value;
        var deliveryMarks = PhysicalLifecycle.ReadsDeliveryMarks(program);
        var instantOrdinals = program.Document.Instructions.Where(i => i.Output.Operation == "output_guard" && i.Output.Parameters["lifecycle"] == OperatingContractScheduleSource.DeliveryLifecycle).Select(i => i.Output.PaymentOrdinal).ToHashSet();
        SidePaymentKey Key(ScheduleDefinitionRow row) => new(sideId, row.PaymentOrdinal!.Value, row.ValueAt!.Value, currency)
        { Timing = instantOrdinals.Contains(row.PaymentOrdinal) ? ValueTimingKind.Instant : ValueTimingKind.UtcPaymentDay };
        var keys = demand.Sources.Select(source => program.Document.Instructions[source.Instruction].Output)
            .Where(row => row.Operation == "discount").Select(Key).Distinct().ToImmutableArray();
        var factors = keys.IsEmpty ? ImmutableArray<SidePaymentFactor>.Empty : discounting.Resolve(keys, basis.Snapshot);
        var requestedKeys = keys.ToHashSet();
        var paymentFactors = new Dictionary<SidePaymentKey, SidePaymentFactor>(keys.Length);
        static MarketDataException InvalidPayment() => new("side_payment_factors",
            "Every requested value date requires exactly one positive factor under the selected context.");
        if (factors.IsDefault || factors.Length != keys.Length) throw InvalidPayment();
        foreach (var factor in factors)
        {
            if (factor is null || !requestedKeys.Remove(factor.Payment) || !factor.Snapshot.HasSameInputs(basis.Snapshot) ||
                !Enum.IsDefined(factor.Source) || !factor.HasValidPaymentDayTerms(context.ValuationAt) || factor.DiscountFactor.CompareTo(default) <= 0 ||
                factor.Source == DiscountFactorSource.Undiscounted && factor.DiscountFactor != ExactDecimal.Parse("1"))
                throw InvalidPayment();
            paymentFactors.Add(factor.Payment, factor);
        }
        foreach (var source in demand.Sources)
        {
            cancellation.ThrowIfCancellationRequested();
            var instruction = program.Document.Instructions[source.Instruction];
            foreach (var lane in new[] { ScheduleInputLanes.Base, ScheduleInputLanes.Scenario })
            {
                var selected = baseId == scenarioId ? ScheduleInputLanes.Base | ScheduleInputLanes.Scenario : lane;
                if (!source.Uses.Any(use => (use & selected) != 0)) continue;
                var id = lane == ScheduleInputLanes.Base ? baseId : scenarioId;
                var address = new ScheduleInputAddress(source.Instruction, id);
                if (inputs.ContainsKey(address)) continue;
                if (ports.TryGetValue(address, out var supplied))
                {
                    inputs.Add(address, supplied);
                    for (var cell = 0; cell < source.Uses.Length; cell++)
                        if ((source.Uses[cell] & selected) != 0) evidence.Add(new(source.Instruction, cell, id), new SchedulePortEvidence(supplied.Value.Values[cell], supplied.Value.States[cell]));
                    continue;
                }
                var market = lane == ScheduleInputLanes.Base ? basis : scenario;
                var resolver = lane == ScheduleInputLanes.Base ? baseResolver : scenarioResolver;
                var row = instruction.Output; var count = source.Uses.Length;
                var numbers = new ScheduleNumber[count]; var states = new ScheduleCellState[count];
                var presence = Enumerable.Repeat(ScheduleCellPresence.NotDemanded, count).ToArray();
                var cells = Enumerable.Range(0, count).Where(cell => (source.Uses[cell] & selected) != 0).ToArray();
                var grid = row.Grid is { } ordinal ? program.Document.Grids[ordinal] : null;
                if (row.Operation == "quantity_input")
                {
                    var values = Volumes(instruction, grid, cells);
                    for (var n = 0; n < cells.Length; n++)
                    {
                        Set(cells[n], new(values[n].Energy.NumeratorValue, values[n].Energy.DenominatorValue), new(values[n].State, SchedulePriceFacts.None) { Stage = values[n].Stage });
                        evidence.Add(new(source.Instruction, cells[n], id), new ScheduleVolumeEvidence(values[n]));
                    }
                }
                else foreach (var cell in cells)
                {
                    cancellation.ThrowIfCancellationRequested();
                    switch (row.Operation)
                    {
                        case "discount":
                            var factor = paymentFactors[Key(row)];
                            if (factor.Source == DiscountFactorSource.CurrencyDefault)
                            {
                                if (factor.RateDefinition is null) throw new MarketDataException("side_payment_factors", "Currency discounting requires its exact rate evidence.");
                                factor.RateDefinition.Require(factor);
                            }
                            Set(cell, ScheduleNumber.Parse(factor.DiscountFactor.ToString()), default);
                            evidence.Add(new(source.Instruction, cell, id), new ScheduleDiscountEvidence(factor)); break;
                        case "asset_capacity":
                            var capacity = Capacity(instruction, grid, cell);
                            Set(cell, capacity.Value, new(VolumeState.Contractual, SchedulePriceFacts.None));
                            evidence.Add(new(source.Instruction, cell, id), capacity.Evidence); break;
                        case OperatingContractScheduleSource.Operation:
                            var operating = OperatingPrice(instruction, market);
                            Set(cell, new(operating.Price.NumeratorValue, operating.Price.DenominatorValue), new(null, operating.State));
                            evidence.Add(new(source.Instruction, cell, id), operating.Evidence); break;
                        case ContractObservationScheduleSource.Operation:
                            var sampled = ContractObservation(instruction, market);
                            Set(cell, new(sampled.Price.NumeratorValue, sampled.Price.DenominatorValue), new(null, sampled.State));
                            evidence.Add(new(source.Instruction, cell, id), sampled.Evidence); break;
                        case AssessmentScheduleSource.Operation:
                            var assessment = Assessment(instruction, market);
                            Set(cell, new(assessment.Price.NumeratorValue, assessment.Price.DenominatorValue), new(null, assessment.State));
                            evidence.Add(new(source.Instruction, cell, id), assessment.Evidence); break;
                        case "price_lookup":
                        case CurvePriceScheduleSource.Operation:
                            var price = grid is null ? Dated(instruction, market, deliveryMarks, availabilityPayments.Contains(instruction.Output.PaymentOrdinal)) : Native(instruction, grid, cell, program.Document.Family, resolver!, nativePriceAttribute);
                            Set(cell, new(price.Price.NumeratorValue, price.Price.DenominatorValue), new(null, price.State));
                            evidence.Add(new(source.Instruction, cell, id), price.Evidence); break;
                        default: throw Invalid("The program requested an unsupported dynamic source.");
                    }
                }
                inputs.Add(address, new(context, id, new(row.OutputKind, row.Grid, row.Unit, row.Currency, row.QuoteMultiplier,
                    [.. numbers], [.. states], [.. presence])));
                void Set(int cell, ScheduleNumber number, ScheduleCellState state)
                { numbers[cell] = number; states[cell] = state; presence[cell] = ScheduleCellPresence.Resolved; }
            }
        }
        return program.Execute(demand, baseId, scenarioId, inputs, cancellation) with { SourceReceipt = new(sideId, program.Identity, demand.Context, evidence.ToImmutable()) };
    }
    private void RequireNative(ScheduleDefinitionGrid? grid)
    {
        if (reference is null || read is null || grid is null || grid.Clock.Revision != reference.Reference || !reference.Clocks.ContainsKey(grid.Clock))
            throw Invalid("Native inputs require the exact retained grid and reference read.");
    }
    private static void RequireUnit(ExactUnitPrice price, ScheduleDefinitionRow row)
    {
        if (price.Unit.Quantity != row.Unit || price.Unit.Currency != row.Currency || price.Unit.Multiplier.ToString() != row.QuoteMultiplier)
            throw Invalid("A price input must retain its exact stored unit and quote multiplier.");
    }
    private static MarketDataException Invalid(string message) => new("side_market_sources", message);
}
