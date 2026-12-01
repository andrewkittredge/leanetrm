using System.Collections.Immutable;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Options;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Trading;

public sealed record SwingVolatilityValue(CurveKey Curve, DateOnly Month, Guid RevisionId, string Volatility);

// Another binding of the trade that governs days of a shared swing period (D508): its retained instrument and held facts.
public sealed record SwingPeer(RetainedGasInstrument Instrument, PhysicalCashState State);

// The whole value of a shared swing period, valued once over every day its bindings govern, and this binding's share of it:
// the exact fraction its gas days of the period bear to all of them (D508). A period with a missed deadline on any binding is
// unassessed on every one: neither amount is known, and this binding's days of it that are not already missing are
// unassessed too (Unassessed), each named for that reason, so each binding's position is incomplete and no day of one
// binding is counted twice.
public sealed record SharedSwingValue(DateOnly From, DateOnly Through, int Days, int PeriodDays, string State, ExactMoney? Counted,
    ExactMoney? Attributed, ImmutableArray<DateOnly> Unassessed)
{
    public const string Reason = "shared_period_unassessed";
    public int UnassessedDays => Unassessed.Length;
}

// Ordinary and counterfactual occurrences retain the same contractual denominator.
internal sealed class RetainedSwingQuantityValuation
{
    internal const string Undecided = "undecided";
    internal const string Missing = "missing_election", Blocked = "period_unassessed";
    private readonly SwingQuantityRight right;
    private readonly ExactQuantity reference;
    private readonly SignedRatio size;
    private readonly DateTimeOffset at;
    // The binding's own periods, and the shared periods it holds days of, each with the right over all of its days (D508).
    private readonly (SwingQuantityRight Right, ImmutableArray<SwingPeriodBudget> Periods) own;
    private readonly ImmutableArray<SharedBudget> shared;
    private readonly ImmutableArray<SwingQuantityDayValue> days;
    private readonly ImmutableArray<EntryDayQuantity> ordinary, hypothetical;
    internal ImmutableArray<SwingDay> Pending { get; }
    internal ImmutableHashSet<SwingDay> MarkedDays { get; }
    internal DateTimeOffset? NextDeadline => days.Where(d => d.Election is null).Select(d => d.Day)
        .Concat(shared.SelectMany(s => s.Peers.SelectMany(p => p.Pending)))
        .Where(d => d.ExerciseAt > at).Select(d => (DateTimeOffset?)d.ExerciseAt).Min();
    internal IEnumerable<SwingElection> PeerElections => shared.SelectMany(s => s.Peers.SelectMany(p => p.Peer.State.SwingElections));
    internal IEnumerable<DateTimeOffset> PeerTransitions => shared.SelectMany(s => s.Peers)
        .Select(p => p.Peer.State.NextSwingElectionEffectiveAt).OfType<DateTimeOffset>();

    private sealed record SharedBudget(SharedSwingPeriod Period, SwingQuantityRight Right, SwingPeriodBudget Budget, int Days,
        ImmutableArray<(SwingPeer Peer, ImmutableArray<SwingDay> Pending)> Peers);

    // A binding values the days its coverage holds, with their elections and its stated share of a cut period (D503), and holds
    // nothing of a right whose days it does not govern (D500). A period it shares is valued with the days and elections of every
    // binding that governs it (D508). Its entries still state every other source day's contract quantity, which fixes the
    // share of a payment over days on both sides of the coverage.
    internal static RetainedSwingQuantityValuation? Governing(SwingQuantityRight right, PhysicalCashState held, DateTimeOffset at) =>
        right.Governed(held.Coverage, held.SwingPeriods, held.SharedSwing) is { } governed ? new(governed, held, at) : null;

    private RetainedSwingQuantityValuation(SwingQuantityRight right, PhysicalCashState held, DateTimeOffset at)
    {
        var coverage = held.Coverage;
        this.right = right;
        this.at = at;
        if (held.NextSwingElectionEffectiveAt <= at)
            throw new MarketDataException("valuation_time_coverage", "Refresh swing election facts at the selected valuation instant.");
        var sourceDays = held.OwnerDays.Where(d => d.Slot == right.PhysicalSlot).ToArray();
        var owner = sourceDays.Where(d => coverage?.Contains(d.Day) != false).ToDictionary(d => d.Day);
        if (owner.Count != right.Days.Length || right.Days.Any(day => !owner.ContainsKey(day.Day)))
            throw PhysicalDeliveryQuantities.Invalid("Swing requires its complete physical source calendar.");
        reference = owner[right.Days[0].Day].Contract;
        if (owner.Values.Any(day => day.Contract != reference))
            throw PhysicalDeliveryQuantities.Invalid("Swing requires a constant retained reference-day quantity.");
        size = new(reference.NumeratorValue, reference.DenominatorValue);
        ImmutableArray<SwingElection> elections = [.. held.SwingElections.Where(e => coverage?.Contains(e.Day) != false)];
        ImmutableArray<SwingElection> Within(IEnumerable<SwingDay> calendar)
        {
            var held = calendar.Select(d => d.Day).ToHashSet();
            return [.. elections.Where(e => held.Contains(e.Day))];
        }
        var independent = SwingFeasibility.Independent(right, held.SharedSwing);
        own = (independent, independent.Days.IsEmpty ? [] : SwingFeasibility.Resolve(independent, reference, Within(independent.Days), at));
        shared = [.. held.SharedSwing.Where(s => right.Days.Any(d => s.Holds(d.Day))).Select(s => Share(s, held, Within(right.Days.Where(d => s.Holds(d.Day)))))];
        var open = ImmutableArray.CreateBuilder<SwingDay>();
        var marked = ImmutableHashSet.CreateBuilder<SwingDay>();
        var display = ImmutableArray.CreateBuilder<SwingQuantityDayValue>();
        var counted = ImmutableArray.CreateBuilder<EntryDayQuantity>();
        var parcels = ImmutableArray.CreateBuilder<EntryDayQuantity>();
        var mine = right.Days.ToHashSet();
        foreach (var period in own.Periods.Concat(shared.Select(s => s.Budget)))
        {
            var needsMark = !period.MissingCoupledPeriod && !SwingChoice.Forced(period, period.Days.Count(d => d.Election is null && d.Day.ExerciseAt > at));
            foreach (var (decision, state) in period.AssessedDays())
            {
                var day = decision.Day;
                bool pending = state == Undecided;
                if (pending && needsMark) marked.Add(day);
                // Another binding's day of a shared period: its peer values and displays it.
                if (!mine.Contains(day)) continue;
                var fact = decision.Election;
                var source = owner[day.Day];
                bool operating = fact is not null && right.QuantityPolicy == SwingQuantityRight.ElectedDeliveryQuantity &&
                    source.Source != PhysicalLifecycle.ContractQuantity;
                var selected = operating ? source.Selected : fact?.Quantity;
                ImmutableArray<DeliveryQuantityEvidence> evidence = fact is null ? [] :
                    [new(PhysicalLifecycle.ElectedQuantity, fact.RevisionId, fact.Evidence), .. operating ? source.Evidence : []];
                display.Add(new(day, state, decision.CommercialRevision, selected, evidence, null, null, null, source.OperationalRecords));
                var actual = selected is null ? SignedRatio.Zero : new SignedRatio(selected.NumeratorValue, selected.DenominatorValue);
                counted.Add(new(day.Day, period.Reference, actual, actual, operating ? source.Source : state, evidence)
                { SwingSourceSlot = right.PhysicalSlot, SwingRight = right.Ordinal, SwingState = state });
                if (pending) open.Add(day);
                var parcel = pending ? period.Reference : SignedRatio.Zero;
                parcels.Add(new(day.Day, period.Reference, parcel, parcel, "swing_reference", []));
            }
        }
        foreach (var day in sourceDays.Where(d => !owner.ContainsKey(d.Day)))
        {
            // Another binding's day: its contract quantity only, nothing taken.
            var outside = new EntryDayQuantity(day.Day, new(day.Contract.NumeratorValue, day.Contract.DenominatorValue), SignedRatio.Zero,
                SignedRatio.Zero, PhysicalLifecycle.ContractQuantity, []);
            counted.Add(outside);
            parcels.Add(outside);
        }
        days = [.. display.OrderBy(d => d.Day.Day)];
        ordinary = [.. counted.OrderBy(d => d.Day)];
        hypothetical = [.. parcels.OrderBy(d => d.Day)];
        Pending = [.. open.OrderBy(d => d.Day)];
        MarkedDays = marked.ToImmutable();
    }

    // One shared period over every day its bindings govern, under the right's own limits and with all their elections. Each
    // binding restates the same right at the same held reference-day quantity, so one budget and one valuation cover them.
    private SharedBudget Share(SharedSwingPeriod period, PhysicalCashState held, ImmutableArray<SwingElection> elections)
    {
        static MarketDataException Scope() => new("swing_model_scope", "A shared swing budget requires the same right and held reference quantity on every binding that governs its days.");
        var calendar = right.Days.Where(d => period.Holds(d.Day)).ToList();
        var mine = calendar.Count;
        var joined = elections.ToBuilder();
        var peers = ImmutableArray.CreateBuilder<(SwingPeer Peer, ImmutableArray<SwingDay> Days)>();
        foreach (var peer in held.SwingPeers.Where(p => period.Bindings.Contains(p.State.BindingId)))
        {
            var state = peer.State;
            if (state.NextSwingElectionEffectiveAt <= at)
                throw new MarketDataException("valuation_time_coverage", "Refresh swing election facts at the selected valuation instant.");
            var terms = peer.Instrument.QuantityRight ?? throw Scope();
            if (Terms(terms) != Terms(right)) throw Scope();
            ImmutableArray<SwingDay> governed = [.. terms.Days.Where(d => period.Holds(d.Day) && state.Coverage?.Contains(d.Day) != false)];
            var days = governed.Select(d => d.Day).ToHashSet();
            if (state.OwnerDays.Where(d => d.Slot == terms.PhysicalSlot && days.Contains(d.Day)).Any(d => d.Contract != reference))
                throw Scope();
            calendar.AddRange(governed);
            joined.AddRange(state.SwingElections.Where(e => days.Contains(e.Day)));
            peers.Add((peer, governed));
        }
        if (!held.SwingPeers.Select(p => p.State.BindingId).Append(held.BindingId).ToHashSet().IsSupersetOf(period.Bindings))
            throw DeliveryDayCoverage.CutRight();
        var (joint, budget) = SwingFeasibility.Joint(right, period, calendar, joined, reference, at);
        var undecided = budget.AssessedDays().Where(d => d.State == Undecided).Select(d => d.Decision.Day).ToHashSet();
        return new(period, joint, budget, mine, [.. peers.Select(p => (p.Peer, (ImmutableArray<SwingDay>)[.. p.Days.Where(undecided.Contains)]))]);
    }

    // Everything but the days and the source slots that hold them.
    private static SwingQuantityRight Terms(SwingQuantityRight r) => r with { PhysicalSlot = 0, Slots = [], Days = [], Stated = [], FirstShared = false };

    internal ImmutableArray<ImmutableArray<EntryDayQuantity>> Entries(ImmutableArray<ImmutableArray<EntryDayQuantity>> other,
        bool counterfactual)
    {
        var result = other.ToBuilder();
        foreach (var slot in right.Slots) result[slot] = counterfactual ? hypothetical : ordinary;
        return result.ToImmutable();
    }

    internal SwingQuantityRightValue Evaluate(SideValuationContext context, ReferenceKey currency, SwingPricingBinding pricing,
        ExerciseMarks? marks, CurveKey curve, Func<int, RetainedProgramValuation> occurrence)
    {
        // Optimize the immutable Instrument in its own orientation. Trade's sign reverses its held result.
        var sign = ((PhysicalCashState)context.BindingState!).Quantity.Amount.ScaledValue.Sign;
        var (physical, fixedAmounts, forwards, sources) = Amounts(context, Pending, right.Slots, right.PhysicalSlot,
            new(sign, 1), occurrence);
        // Each peer prices its own open days of a shared period with its own Sides, in the same scenario.
        foreach (var peer in shared.SelectMany(s => s.Peers).Where(p => !p.Pending.IsEmpty))
        {
            var peerContext = context.RetainedPrograms!.SwingPeers.Single(p => ReferenceEquals(p.Peer.State, peer.Peer.State)).Context;
            if (peer.Peer.Instrument.SwingCurve != curve)
                throw new MarketDataException("swing_model_scope", "A shared swing budget requires one physical source curve.");
            var amounts = peer.Peer.Instrument.SharedSwingAmounts(peerContext, peer.Pending);
            foreach (var (day, value) in amounts.Physical) physical.Add(day, value);
            foreach (var (day, value) in amounts.Fixed) fixedAmounts.Add(day, value);
        }
        var monthly = MarkedDays.Select(d => new DateOnly(d.Day.Year, d.Day.Month, 1)).Distinct().Order().ToDictionary(m => m, m =>
        {
            var mark = (marks ?? throw ExerciseMarks.Missing()).Volatility(curve, m);
            return new SwingVolatilityValue(curve, m, mark.Id, context.ExerciseVolatility(mark).Format(30, MidpointRounding.ToEven));
        });
        SwingUnitPayoffDay Input(SwingDay day) => SwingUnitChoiceInputs.FromHeld(day, physical[day.Day], fixedAmounts[day.Day], size,
            MarkedDays.Contains(day) ? LatticeDecimal.Parse(monthly[new(day.Day.Year, day.Day.Month, 1)].Volatility) : null);
        var unit = Pending.Concat(shared.SelectMany(s => s.Peers.SelectMany(p => p.Pending))).ToDictionary(d => d, Input);
        SwingUnitResult Solve(SwingQuantityRight r, ImmutableArray<SwingPeriodBudget> periods) => SwingChoice.Value(
            new SwingUnitChoiceInputs(r, periods, [.. periods.SelectMany(p => p.Days).Select(d => d.Day).Where(unit.ContainsKey).Select(d => unit[d])],
                size, context.UnitEvaluation.CalculationAt, pricing), context.UnitEvaluation.Cancellation);
        // The binding's own periods and each shared period are separate budgets, solved apart. A shared period is valued once
        // over all its days and this binding takes exactly the fraction its gas days bear to them; nothing is rounded, so the
        // bindings' shares add up to the whole (D508).
        var results = new List<(SwingUnitResult Result, SignedRatio Share)>();
        if (!own.Right.Days.IsEmpty) results.Add((Solve(own.Right, own.Periods), new(1, 1)));
        var wholes = shared.Select(s => (Budget: s, Result: Solve(s.Right, [s.Budget]), Share: new SignedRatio(s.Days, s.Period.Days))).ToArray();
        results.AddRange(wholes.Select(w => (w.Result, w.Share)));
        ExactMoney Held(SignedRatio value) => ExactMoney.FromFraction(value.Numerator * sign, value.Denominator, currency);
        var countedToUs = SignedRatio.Sum(results.Select(r => r.Result.CountedToUs * r.Share));
        var intrinsicToUs = SignedRatio.Sum(results.Select(r => r.Result.IntrinsicToUs * r.Share));
        var plan = results.SelectMany(r => r.Result.Plan).Where(p => unit.ContainsKey(p.Day) && Pending.Contains(p.Day))
            .ToDictionary(p => p.Day, p => ExactQuantity.FromRatio(p.QuantityRatio * size, reference.Specification));
        // A shared period blocked by a missed deadline on any binding leaves this binding's share of it unassessed too.
        ImmutableArray<DateOnly> Unassessed(SharedBudget s) => s.Budget.MissingCoupledPeriod
            ? [.. days.Where(d => s.Period.Holds(d.Day.Day) && d.State is not (Missing or Blocked)).Select(d => d.Day.Day)] : [];
        int missing = days.Count(d => d.State is Missing or Blocked) + shared.Sum(s => Unassessed(s).Length);
        var assessed = !(unit.Count == 0 && missing > 0);
        return new SwingQuantityRightValue(right, reference, pricing, [.. own.Periods, .. shared.Select(s => s.Budget)], [..days.Select(d => d with { Forward = forwards.GetValueOrDefault(d.Day.Day),
            PlannedQuantity = plan.GetValueOrDefault(d.Day), UnitPayoff = unit.GetValueOrDefault(d.Day) })],
            [.. monthly.Values], NextDeadline, "assessed_remaining_right", Pending.Length, assessed ? Held(countedToUs) : null,
            unit.Count == 0 ? null : new(right.PlanRule, "assessed_unelected_days", plan.Count, missing, Held(intrinsicToUs)),
            results.Select(r => r.Result.Estimate).Aggregate((a, b) => a.Plus(b)), results.Select(r => r.Result.Work).Aggregate((a, b) => a.Plus(b)),
            sources, context.RetainedPrograms!.Scenario.Graph.Plan.Context.KnownAt)
        {
            Shared = [..wholes.Select(w => w.Budget.Budget.MissingCoupledPeriod
                ? new SharedSwingValue(w.Budget.Period.From, w.Budget.Period.Through, w.Budget.Days, w.Budget.Period.Days, Blocked, null, null, Unassessed(w.Budget))
                : new SharedSwingValue(w.Budget.Period.From, w.Budget.Period.Through, w.Budget.Days, w.Budget.Period.Days, "assessed",
                    Held(w.Result.CountedToUs), Held(w.Result.CountedToUs * w.Share), []))]
        };
    }

    // The signed amounts to us, per pending day, of the physical source and of the fixed payments the right covers: each pending
    // day in an occurrence contributes one equal hypothetical parcel.
    internal static (Dictionary<DateOnly, SignedRatio> Physical, Dictionary<DateOnly, SignedRatio> Fixed,
        Dictionary<DateOnly, string> Forwards, ImmutableArray<SwingForwardInput> Sources) Amounts(SideValuationContext context, ImmutableArray<SwingDay> pending,
        ImmutableArray<int> slots, int physicalSlot, SignedRatio orientation, Func<int, RetainedProgramValuation> occurrence)
    {
        var uncertain = pending.ToDictionary(d => d.Day, _ => SignedRatio.Zero);
        var certain = pending.ToDictionary(d => d.Day, _ => SignedRatio.Zero);
        var forwards = new Dictionary<DateOnly, string>();
        ImmutableArray<SwingForwardInput> sources = [];
        if (pending.IsEmpty) return (uncertain, certain, forwards, sources);
        foreach (var slot in slots)
        {
            var physical = slot == physicalSlot;
            var amounts = physical ? uncertain : certain;
            var factor = context.RetainedPrograms!.HeldFactors[slot] * orientation;
            var side = occurrence(slot);
            if (physical)
            {
                var run = side.Execution;
                var receipts = run.SourceReceipt?.Cells ?? throw new MarketDataException("swing_model_scope", "The swing forward requires its retained price receipt.");
                var selected = ((RetainedProgramSchedule)side.Schedule).Program.Document.Instructions
                    .Where(i => i.Output.Operation == "price_lookup")
                    .Select(i => receipts.GetValueOrDefault(new(i.Output.Ordinal, 0, run.ScenarioId)) ??
                        receipts.GetValueOrDefault(new(i.Output.Ordinal, 0, run.BaseScenarioId)))
                    .OfType<ScheduleDatedPriceEvidence>().DistinctBy(e => e.Lookup.Market);
                sources = [..selected.Where(e=>Enumerable.Range(0,e.Lookup.Contract.DeliveryTo.DayNumber-e.Lookup.Contract.DeliveryFrom.DayNumber)
                        .Any(offset=>uncertain.ContainsKey(e.Lookup.Contract.DeliveryFrom.AddDays(offset))))
                    .OrderBy(e=>e.Lookup.Contract.DeliveryFrom)
                    .Select(e=>new SwingForwardInput(e.Lookup.Market,e.Lookup.Contract.DeliveryFrom,e.Lookup.Contract.DeliveryTo,
                        e.Resolution.Price.ToExactString(),[..e.Resolution.Lineage.OrderBy(o=>o.Id)]))];
            }
            var rows = side.Lifecycle!.Rows;
            for (var index = 0; index < rows.Length; index++)
            {
                var row = rows[index];
                var covered = Enumerable.Range(0, row.DeliveryTo.DayNumber - row.DeliveryFrom.DayNumber)
                    .Select(row.DeliveryFrom.AddDays).Where(amounts.ContainsKey).ToArray();
                if (covered.Length == 0) continue;
                // Each pending day in the occurrence contributes one equal hypothetical parcel.
                // The concrete Side has applied its own payment terms and quantity denominator.
                var gross = (physical ? row.Unrealized : row.Expected)!.Ratio;
                if (physical)
                {
                    if (gross.Numerator.Sign <= 0)
                        throw new MarketDataException("swing_model_scope", "The one-factor swing model requires positive physical forwards.");
                    forwards.Add(row.DeliveryFrom, PhysicalForward(side, index));
                }
                var share = gross * factor * new SignedRatio(1, covered.Length);
                foreach (var day in covered) amounts[day] += share;
            }
        }
        return (uncertain, certain, forwards, sources);
    }

    // The counterfactual entries of a peer's open days of a shared period, as its own valuation states them: a reference
    // parcel on each of them, nothing taken on any other day it governs, and every other source day's contract quantity (D508).
    internal static ImmutableArray<ImmutableArray<EntryDayQuantity>> Parcels(ImmutableArray<ImmutableArray<EntryDayQuantity>> other,
        SwingQuantityRight right, PhysicalCashState held, ImmutableArray<SwingDay> pending)
    {
        var open = pending.Select(d => d.Day).ToHashSet();
        ImmutableArray<EntryDayQuantity> parcels = [..held.OwnerDays.Where(d => d.Slot == right.PhysicalSlot).OrderBy(d => d.Day).Select(day =>
        {
            var contract = new SignedRatio(day.Contract.NumeratorValue, day.Contract.DenominatorValue);
            var parcel = open.Contains(day.Day) ? contract : SignedRatio.Zero;
            return held.Coverage?.Contains(day.Day) != false ? new EntryDayQuantity(day.Day, contract, parcel, parcel, "swing_reference", [])
                : new EntryDayQuantity(day.Day, contract, SignedRatio.Zero, SignedRatio.Zero, PhysicalLifecycle.ContractQuantity, []);
        })];
        var result = other.ToBuilder();
        foreach (var slot in right.Slots) result[slot] = parcels;
        return result.ToImmutable();
    }

    private static string PhysicalForward(RetainedProgramValuation side, int contribution)
    {
        var document = ((RetainedProgramSchedule)side.Schedule).Program.Document;
        var guard = document.Instructions[side.Execution.Contributions[contribution].Instruction];
        var amount = SideScheduleInspection.Operand(document, guard, "amount");
        var price = side.Execution.Values[SideScheduleInspection.Operand(document, amount, "price").Output.Ordinal];
        var (column, cell) = SideScheduleInspection.Column(price, 0);
        var point = column.Values[cell];
        return ExactNumberText.Format(new(point.Numerator, point.Denominator));
    }
}
