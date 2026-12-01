using System.Collections.Immutable;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Trading;

// Each quantity is a reduced fraction of one reference-day parcel on PhysicalSlot.
[EconomicDefinition("gas_swing_quantity_right_v1")]
public sealed record SwingQuantityRight(
    [property: IdentityField] int Ordinal,
    [property: IdentityField] int PhysicalSlot,
    [property: IdentityField] ImmutableArray<int> Slots,
    [property: IdentityField] ExerciseHolder Holder,
    [property: IdentityField] SignedRatio Minimum,
    [property: IdentityField] SignedRatio Maximum,
    [property: IdentityField] SignedRatio Step,
    [property: IdentityField] string Period,
    [property: IdentityField] SignedRatio? Lower,
    [property: IdentityField] SignedRatio? Upper,
    [property: IdentityField] string? TotalBasis,
    [property: IdentityField] int? ChangeCount,
    [property: IdentityField] string? CountRule,
    [property: IdentityField] string QuantityPolicy,
    [property: IdentityField] string PlanRule,
    [property: IdentityField] string DeadlineRule,
    [property: IdentityField] int LeadHours,
    [property: IdentityField] ImmutableArray<SwingDay> Days)
{
    public const string ElectedDeliveryQuantity = "swing_elected_delivery_quantity_v1";
    public const string Term = "term", Month = "delivery_month", PerDay = "per_day_v1", PerPeriod = "per_period_v1";
    public const string DiffersFromBase = "differs_from_base_v1", Elected = "swing_elected_quantity_v1";
    public const string ForwardPlan = "best_plan_on_forwards_v1", Deadline = "lead_before_first_gas_day_v1";
    internal static readonly SignedRatio Base = new(1, 1);
    internal bool HasTotal => Lower.HasValue || Upper.HasValue;

    internal SignedRatio IndexOf(SignedRatio aboveMinimum) => aboveMinimum * new SignedRatio(Step.Denominator, Step.Numerator);
    internal int PeriodOf(DateOnly day) => Period == Term ? 0 : day.Year * 12 + day.Month;

    // Limits stated for single periods, each named by the first retained day of its period (D503): a successor's first
    // period, and a binding's own share of a period an amendment cut. They replace the right's per-period totals and
    // changed-day count for that period only; a per-day total always follows the days a binding holds.
    [IdentityField] public ImmutableArray<SwingPeriodLimits> Stated { get; init; } = [];
    // A successor's first period held in one budget shared with the bindings before it (D508): it has no limits of its own
    // and is valued only with them.
    [IdentityField] public bool FirstShared { get; init; }
    internal bool StatesPeriods => HasTotal && TotalBasis == PerPeriod || ChangeCount.HasValue;

    // The days a binding governs (D500), or none of the right when it holds none of its days. A period its coverage cuts
    // takes the binding's stated share (D503) or is one budget shared with other bindings (D508); one coupled by a
    // per-period total or a changed-day count refuses without either.
    public SwingQuantityRight? Governed(DeliveryDayCoverage? coverage, ImmutableArray<SwingPeriodLimits> shares = default,
        ImmutableArray<SharedSwingPeriod> shared = default)
    {
        if (coverage is null) return this;
        ImmutableArray<SwingDay> governed = [.. Days.Where(day => coverage.Contains(day.Day))];
        if (governed.IsEmpty) return null;
        ImmutableArray<SwingPeriodLimits> stated = shares.IsDefaultOrEmpty ? Stated : [.. Stated.Where(s => !shares.Any(k => k.From == s.From)), .. shares];
        foreach (var period in Days.GroupBy(day => PeriodOf(day.Day)))
        {
            if (!StatesPeriods || !coverage.Cuts(period.First().Day, period.Last().Day.AddDays(1))) continue;
            var from = period.First(day => coverage.Contains(day.Day)).Day;
            if (!stated.Any(s => s.From == from) && (shared.IsDefault || !shared.Any(s => s.Holds(from)))) throw DeliveryDayCoverage.CutRight();
        }
        return this with { Days = governed, Stated = [.. stated.Where(s => governed.Any(day => day.Day == s.From))] };
    }
}

// A swing period whose right's own limits are one budget across bindings of a trade (D508): its first and last swing days,
// the gas days all those bindings govern of it, and the bindings, this one included.
public sealed record SharedSwingPeriod(DateOnly From, DateOnly Through, int Days, ImmutableArray<Guid> Bindings)
{
    public bool Holds(DateOnly day) => From <= day && day <= Through;
}

// The totals, as fractions of one reference-day parcel, and changed-day count stated for one period from its first retained day.
[EconomicDefinition("gas_swing_period_limits_v1")]
public sealed record SwingPeriodLimits(
    [property: IdentityField] DateOnly From,
    [property: IdentityField] SignedRatio? Lower,
    [property: IdentityField] SignedRatio? Upper,
    [property: IdentityField] int? ChangeCount);

// A suggestion for review, never a recorded split (D503): the kept binding's share of a period total in proportion to the
// gas days it holds, rounded once half-even to the 18-place wire precision, and the remainder on the successor.
public static class SwingPeriodSplit
{
    public static (SignedRatio Kept, SignedRatio Successor) ProRata(SignedRatio total, int keptDays, int periodDays)
    {
        if (total.CompareTo(SignedRatio.Zero) < 0 || keptDays < 1 || keptDays >= periodDays)
            throw new MarketDataException("swing_split", "Split a nonnegative period total between gas days on both sides of the effective day.");
        var kept = HalfEven18.Round(total * new SignedRatio(keptDays, periodDays));
        return (kept, total - kept);
    }
}

public sealed record SwingQuantityDay(SwingDay Day, SwingElection? CommercialRevision, SignedRatio? QuantityRatio)
{
    public SwingElection? Election => CommercialRevision is { Quantity: not null } ? CommercialRevision : null;
}

public sealed record SwingPeriodBudget(SwingQuantityRight Right, ImmutableArray<SwingQuantityDay> Days,
    DateTimeOffset AssessmentAt, SignedRatio Reference, SignedRatio? AppliedLower, SignedRatio? AppliedUpper, SignedRatio Elected,
    SignedRatio RemainingMinimum, SignedRatio RemainingMaximum, int ChangedDays, int? AvailableChanges)
{
    public int? ChangeLimit { get; init; }
    internal bool MissingCoupledPeriod => (Right.HasTotal || Right.ChangeCount.HasValue) &&
        Days.Any(d => d.Election is null && d.Day.ExerciseAt <= AssessmentAt);

    public IEnumerable<(SwingQuantityDay Decision, string State)> AssessedDays()
    {
        var blocked = MissingCoupledPeriod;
        foreach (var day in Days)
        {
            var state = day.Election is not null ? PhysicalLifecycle.ElectedQuantity :
                day.Day.ExerciseAt <= AssessmentAt ? RetainedSwingQuantityValuation.Missing :
                blocked ? RetainedSwingQuantityValuation.Blocked : RetainedSwingQuantityValuation.Undecided;
            yield return (day, state);
        }
    }
}

public sealed class SwingTermFieldException(string code, string field, string message) : MarketDataException(code, message)
{
    public string Field { get; } = field;
}

public static partial class SwingFeasibility
{
    public static ImmutableArray<SwingPeriodBudget> Resolve(SwingQuantityRight right, ExactQuantity reference,
        ImmutableArray<SwingElection> elections, DateTimeOffset assessmentAt) => Resolve(right, reference, elections, assessmentAt, structural: false);

    // Structurally, as booking admits a right, a first period held in a shared budget takes no totals of its own (D508);
    // otherwise such a period is resolved only with the bindings that share it.
    internal static ImmutableArray<SwingPeriodBudget> Resolve(SwingQuantityRight right, ExactQuantity reference,
        ImmutableArray<SwingElection> elections, DateTimeOffset assessmentAt, bool structural)
    {
        var facts = Selected(right, reference, elections, assessmentAt);
        var periods = right.Days.GroupBy(d => right.PeriodOf(d.Day));
        return [..periods.Select(period => ResolvePeriod(right, [..period.Select(day => facts.TryGetValue(day.Day, out var fact)
            ? new SwingQuantityDay(day, fact.Revision, fact.Quantity) : new(day, null, null))], assessmentAt, new(reference.NumeratorValue, reference.DenominatorValue),
            structural))];
    }

    // The days of a binding's right outside the periods it shares: its own periods (D508). A shared first period leaves them.
    public static SwingQuantityRight Independent(SwingQuantityRight right, ImmutableArray<SharedSwingPeriod> shared)
    {
        ImmutableArray<SwingDay> own = [.. right.Days.Where(d => !shared.Any(s => s.Holds(d.Day)))];
        return right with { Days = own, FirstShared = right.FirstShared && own.FirstOrDefault()?.Day == right.Days[0].Day };
    }

    // One shared period over every day its bindings govern, as one budget of the right's own limits with all their elections
    // (D508). Missing or extra days refuse: the bindings must hold the whole period between them.
    public static (SwingQuantityRight Right, SwingPeriodBudget Budget) Joint(SwingQuantityRight right, SharedSwingPeriod period,
        IEnumerable<SwingDay> days, IEnumerable<SwingElection> elections, ExactQuantity reference, DateTimeOffset assessmentAt)
    {
        ImmutableArray<SwingDay> calendar = [.. days.OrderBy(d => d.Day)];
        if (calendar.Length != period.Days || calendar.Any(d => !period.Holds(d.Day))) throw DeliveryDayCoverage.CutRight();
        var joint = right with { Days = calendar, Stated = [], FirstShared = false };
        var budget = Resolve(joint, reference, [.. elections], assessmentAt);
        if (budget.Length != 1) throw DeliveryDayCoverage.CutRight();
        return (joint, budget[0]);
    }

    // The days whose commercial election selected at the assessment names a quantity. The budgets of their periods are the
    // valuation's, under the limits the held binding applies (D503).
    public static ImmutableHashSet<DateOnly> ElectedDays(SwingQuantityRight right, ExactQuantity reference,
        ImmutableArray<SwingElection> elections, DateTimeOffset assessmentAt) =>
        [.. Selected(right, reference, elections, assessmentAt).Where(fact => fact.Value.Quantity is not null).Select(fact => fact.Key)];

    private static Dictionary<DateOnly, (SwingElection Revision, SignedRatio? Quantity)> Selected(SwingQuantityRight right, ExactQuantity reference,
        ImmutableArray<SwingElection> elections, DateTimeOffset assessmentAt)
    {
        RequireQuantityTerms(right);
        return SelectElections(right.Ordinal, right.Holder, right.Days, reference, elections, assessmentAt, quantity =>
        {
            if (quantity.Specification != reference.Specification)
                throw InvalidElection("Supply the swing election in its retained native unit.");
            var ratio = new SignedRatio(quantity.NumeratorValue, quantity.DenominatorValue) *
                new SignedRatio(reference.DenominatorValue, reference.NumeratorValue);
            if (ratio.CompareTo(right.Minimum) < 0 || ratio.CompareTo(right.Maximum) > 0)
                throw InvalidElection("The swing election lies outside the retained daily range.");
            return ratio;
        });
    }

    private static SwingPeriodBudget ResolvePeriod(SwingQuantityRight right, ImmutableArray<SwingQuantityDay> days, DateTimeOffset at, SignedRatio reference,
        bool structural)
    {
        var multiplier = new SignedRatio(right.TotalBasis == SwingQuantityRight.PerDay ? days.Length : 1, 1);
        var stated = right.Stated.FirstOrDefault(s => s.From == days[0].Day.Day);
        var perPeriod = stated is not null && right.TotalBasis == SwingQuantityRight.PerPeriod;
        var lower = perPeriod ? stated!.Lower : right.Lower * multiplier;
        var upper = perPeriod ? stated!.Upper : right.Upper * multiplier;
        var limit = stated is null ? right.ChangeCount : stated.ChangeCount;
        if (right.FirstShared && days[0].Day == right.Days[0])
        {
            if (!structural) throw DeliveryDayCoverage.CutRight();
            if (right.TotalBasis == SwingQuantityRight.PerPeriod) (lower, upper) = (null, null);
        }
        var elected = SignedRatio.Zero;
        var open = 0;
        var changed = 0;
        foreach (var day in days)
        {
            if (day.QuantityRatio is not { } quantity) { open++; continue; }
            elected += quantity;
            if (quantity != SwingQuantityRight.Base) changed++;
        }
        var available = limit - changed;
        if (available < 0)
            throw new SwingTermFieldException("swing_feasibility", "changeCount", "Elections exceed the changed-day count in this period.");
        var k = new SignedRatio(Math.Min(open, available ?? open), 1);
        var atBase = new SignedRatio(open, 1);
        var minimum = atBase - k * (SwingQuantityRight.Base - right.Minimum);
        var maximum = atBase + k * (right.Maximum - SwingQuantityRight.Base);
        if (lower is { } low && (low - elected).CompareTo(maximum) > 0)
            throw new SwingTermFieldException("swing_feasibility", "totalMinimum", "The remaining days cannot reach the applied minimum.");
        if (upper is { } high && (high - elected).CompareTo(minimum) < 0)
            throw new SwingTermFieldException("swing_feasibility", "totalMaximum", "The remaining days exceed the applied maximum.");
        if (lower is { } l && (l - elected).CompareTo(minimum) > 0) minimum = l - elected;
        if (upper is { } u && (u - elected).CompareTo(maximum) < 0) maximum = u - elected;
        return new(right, days, at, reference, lower, upper, elected, minimum, maximum, changed, available) { ChangeLimit = limit };
    }

    private static void RequireQuantityTerms(SwingQuantityRight r)
    {
        static bool Nonnegative(SignedRatio value) => value.Denominator.Sign > 0 && value.Numerator.Sign >= 0;
        if (r is null || r.Ordinal < 0 || r.PhysicalSlot < 0 || r.Slots.IsDefaultOrEmpty || !r.Slots.Contains(r.PhysicalSlot) ||
            r.Slots.Any(slot => slot < 0) || r.Slots.Distinct().Count() != r.Slots.Length || !Enum.IsDefined(r.Holder))
            throw InvalidRight("Select one physical source, its covered slots and the contractual holder.");
        static void Check(bool valid, string field, string message)
        {
            if (!valid) throw new SwingTermFieldException("swing_right", field, message);
        }
        Check(r.Period is SwingQuantityRight.Term or SwingQuantityRight.Month, "limitPeriod", "Select term or delivery-month limits.");
        Check(r.HasTotal ? r.TotalBasis is SwingQuantityRight.PerDay or SwingQuantityRight.PerPeriod : r.TotalBasis is null,
            "totalBasis", "Supply the total basis exactly when specifying a total.");
        Check(r.ChangeCount is null or >= 0, "changeCount", "Supply a nonnegative changed-day count.");
        Check(r.ChangeCount.HasValue ? r.CountRule == SwingQuantityRight.DiffersFromBase : r.CountRule is null,
            "countRule", "Select the reference-day count rule exactly when specifying a count.");
        Check(r.QuantityPolicy is SwingQuantityRight.Elected or SwingQuantityRight.ElectedDeliveryQuantity,
            "quantityPolicy", "Select the quantity governed by the physical source.");
        Check(r.PlanRule == SwingQuantityRight.ForwardPlan, "planRule", "Select the installed forward-planning rule.");
        Check(r.DeadlineRule == SwingQuantityRight.Deadline, "deadlineRule", "Select the installed deadline rule.");
        Check(r.LeadHours >= 0, "leadHours", "Supply a nonnegative deadline lead.");
        Check(!r.Days.IsDefaultOrEmpty && r.Days.Length <= GasQuantityTerms.MaximumOperatingDays, "side", "Select a supported gas-day calendar.");
        Check(Nonnegative(r.Step) && !r.Step.Numerator.IsZero, "planningStep", "Supply a positive planning step.");
        Check(Nonnegative(r.Minimum) && r.Minimum.CompareTo(SwingQuantityRight.Base) <= 0, "dailyMinimum", "The daily minimum must lie between zero and the reference quantity.");
        Check(Nonnegative(r.Maximum) && r.Maximum.CompareTo(SwingQuantityRight.Base) >= 0, "dailyMaximum", "The daily maximum must include the reference quantity.");
        Check(r.IndexOf(SwingQuantityRight.Base - r.Minimum).Denominator.IsOne && r.IndexOf(r.Maximum - r.Minimum).Denominator.IsOne,
            "planningStep", "The planning grid must contain the reference and both daily endpoints.");
        Check(r.Lower is null || Nonnegative(r.Lower.Value), "totalMinimum", "Supply a nonnegative minimum total.");
        Check(r.Upper is null || Nonnegative(r.Upper.Value), "totalMaximum", "Supply a nonnegative maximum total.");
        Check(r.Upper - r.Lower is not { } width || width.CompareTo(r.Step) >= 0, "totalMaximum", "Paired stated limits must span at least one planning step.");
        RequireCalendar(r.Days);
        Check(!r.FirstShared || r.StatesPeriods && !r.Stated.Any(s => s?.From == r.Days[0].Day), "firstPeriod",
            "A first period held in a shared budget is coupled by the right's own limits and states none of its own.");
        // A statement names the first retained day of one period and states exactly the per-period totals and count the
        // right couples that period with (D503).
        var firsts = r.Days.GroupBy(d => r.PeriodOf(d.Day)).Select(p => p.First().Day).ToHashSet();
        foreach (var s in r.Stated)
        {
            Check(s is not null && firsts.Contains(s.From) && r.StatesPeriods && r.Stated.Count(o => o?.From == s.From) == 1,
                "firstPeriod", "State limits once for the first retained day of a period the right couples by a per-period total or a count.");
            var totals = r.TotalBasis == SwingQuantityRight.PerPeriod;
            Check(s!.Lower.HasValue == (totals && r.Lower.HasValue) && (s.Lower is null || Nonnegative(s.Lower.Value)),
                "firstPeriod.totalMinimum", "State the period's own minimum exactly when the right has a per-period minimum.");
            Check(s.Upper.HasValue == (totals && r.Upper.HasValue) && (s.Upper is null || Nonnegative(s.Upper.Value)),
                "firstPeriod.totalMaximum", "State the period's own maximum exactly when the right has a per-period maximum.");
            Check(s.ChangeCount.HasValue == r.ChangeCount.HasValue && s.ChangeCount is null or >= 0,
                "firstPeriod.changeCount", "State the period's own changed-day count exactly when the right counts changed days.");
            Check(s.Upper - s.Lower is not { } span || span.CompareTo(r.Step) >= 0, "firstPeriod.totalMaximum", "Paired stated limits must span at least one planning step.");
        }
    }
}
