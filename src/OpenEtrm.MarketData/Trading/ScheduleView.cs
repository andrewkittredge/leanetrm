using System.Collections.Immutable;
using System.Globalization;
using OpenEtrm.MarketData.Physical;
using OpenEtrm.MarketData.Power;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Trading;

public enum ScheduleViewMeasure { Quantity, Price, Amount }
// A numeric Value is an exact decimal string, or an exact reduced "a/b" ratio when it
// is not exact at the working scale or lies beyond the working decimal range.
// trade.payment_at holds an ISO-8601 UTC instant instead. A null Value means the
// level has no value there, never zero; delivered and remaining split whole pieces.
public sealed record ScheduleViewCell(string? Value, ImmutableArray<string> Sources)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? QuantityPart { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<ExerciseSchedulePeriod> ExercisePeriods { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceQuantity { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<DeliveryQuantityEvidence> QuantityEvidence { get; init; }
}
public sealed record ScheduleViewRow(string Key, string? Parent, string Level, DateTimeOffset Start, DateTimeOffset End, string? OperatingDate,
    ImmutableDictionary<string, ScheduleViewCell> Cells, bool Delivered);
public sealed record ScheduleView(ImmutableArray<string> Levels, ImmutableArray<ScheduleViewRow> Rows, ImmutableDictionary<string, ScheduleViewCell> Totals,
    ImmutableDictionary<string, ScheduleViewCell>? Delivered, ImmutableDictionary<string, ScheduleViewCell>? Remaining, int DeliveredLeaves, int Leaves, DateTimeOffset ValuationAt)
{
    public int UnassessedDays { get; init; }
    public bool Incomplete => UnassessedDays != 0;

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<ExerciseGroupReport> Groups { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<SwingRightReport> SwingRights { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ProgressBasis { get; init; }
}
// An operational quantity recorded for one operating day, as the view shows it (signed and scaled like the side's
// quantities), and the kind of record it is: nominated, confirmed, scheduled or allocated.
public sealed record ScheduleViewQuantity(SignedRatio Quantity, string Source);
// Scale is the trade's booked quantity scaling and Coefficient the side's signed
// membership, an exact ratio; both apply to quantities and amounts, never to prices.
// Recorded replaces the shown quantity of the days it names; their amounts stay the evaluated contract's.
public sealed record SideViewInput(string Code, BookedSideEvaluation Evaluation, BookedSideProgram Program, ExactDecimal Scale, SignedRatio Coefficient,
    ImmutableArray<(string Column, ScheduleViewMeasure Measure)> Columns, ImmutableDictionary<DateOnly, ScheduleViewQuantity>? Recorded = null,
    ImmutableDictionary<DateOnly, EntryDayQuantity>? FollowedDays = null, QuantityPart? Part = null)
{
    // A monthly payment keeps its display grain even when its retained interval is one operating day.
    public bool MonthlyScalarRows { get; init; }
    // Rows from the Side's lifecycle, before held scaling, with absolute evidence quantities.
    public ImmutableDictionary<DateOnly, PhysicalLifecycleRow>? ReportedRows { get; init; }
    public ImmutableArray<ExerciseGroupReport> ExerciseGroups { get; init; } = [];
    public ImmutableArray<SwingRightReport> SwingRights { get; init; } = [];
    // A controlled membership has one right and its contiguous, ordered periods.
    internal ImmutableArray<ExerciseSchedulePeriod> Periods(DateOnly from, DateOnly to)
    {
        if (ExerciseGroups.IsEmpty) return [];
        int first = 0, end = ExerciseGroups.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (ExerciseGroups[middle].To <= from) first = middle + 1;
            else end = middle;
        }
        var periods = ImmutableArray.CreateBuilder<ExerciseSchedulePeriod>();
        for (int n = first; n < ExerciseGroups.Length && ExerciseGroups[n].From < to; n++)
            periods.Add(ExerciseGroups[n].SchedulePeriod());
        return periods.ToImmutable();
    }
}

// Every value comes from an evaluated contribution: its amount, and the quantity
// and price operands of its amount instruction, on the contribution's own grid
// cell or scalar delivery window. Coarser rows hold exact sums; a coarser price
// is shown only when every child agrees. Nothing is averaged or inferred. The one
// exception is a gas day the whole-gas-day lifecycle has taken out of its measure:
// it shows its retained contract quantity, tagged delivered, with no price or amount.
// The boundary maps an operating date to its starting instant (for gas, the
// gas-day clock's Boundary); scalar windows and day cells are anchored on it.
// Every side must be evaluated under one pinned context, whose valuation instant
// marks the rows already delivered.
public static class ScheduleViews
{
    // The exact quantity projection does not depend on UI column names or on
    // whether the chosen side code can be represented in a combined grid.
    public static SignedRatio TotalQuantity(SideViewInput side, Func<DateOnly, DateTimeOffset> boundary) =>
        SignedRatio.Sum(Pieces(side with { Code = "quantity", Columns = [("quantity", ScheduleViewMeasure.Quantity)] }, boundary)
            .Where(piece => piece.Quantity is not null).Select(piece => piece.Quantity!.Value));
    public const string NetCash = "trade.net_cash", PaymentAt = "trade.payment_at";
    private static readonly string[] Supported = ["term", "month", "day"];
    // One canonical tag order; a set of tags is a bit mask over it.
    private static readonly string[] Tags = ["contract", "forecast", "meter", "fwd", "actual", "modeled", "fixed", "estimated", "nominated", "confirmed", "scheduled", "allocated", "delivered", "allocated_final", "allocated_provisional", "contingent", "assessed", "unassessed", "not_applicable", "elected", "undecided"];
    private static readonly string[] RecordedTags = ["nominated", "confirmed", "scheduled", "allocated"];
    private const int ContractTag = 1 << 0, DeliveredTag = 1 << 12, ContingentTag = 1 << 15;
    private static readonly (SchedulePriceFacts Fact, int Tag)[] PriceTags = [(SchedulePriceFacts.Fixed,0),(SchedulePriceFacts.Projected,3),
        (SchedulePriceFacts.Actual,4),(SchedulePriceFacts.Modeled,5),(SchedulePriceFacts.PublishedFixing,6),(SchedulePriceFacts.Estimated,7)];
    private sealed record Piece(SideViewInput Side, string Level, string Month, string? Day, DateTimeOffset Start, DateTimeOffset End,
        SignedRatio? Quantity, SignedRatio? Price, SignedRatio? Amount, int QuantityTags, int PriceTags, int AmountTags, DateTimeOffset? Payment, ReferenceKey? Currency,
        ImmutableArray<DeliveryQuantityEvidence> QuantityEvidence, SignedRatio? SourceQuantity, ImmutableArray<ExerciseSchedulePeriod> Periods, ReportedDayQuantity? Reported = null, ImmutableArray<MissingDayAssessment> Missing = default);

    // A coverage limits the view to the gas days one binding governs. A day cell or a payment window inside it is shown;
    // one outside it is not the binding's. A window across its edge would need a share of its amount, which a view never
    // infers, so it refuses.
    public static ScheduleView Build(ImmutableArray<SideViewInput> sides, ImmutableArray<string> levels, Func<DateOnly, DateTimeOffset> boundary,
        bool independentIntervals = false, DeliveryDayCoverage? coverage = null)
    {
        if (sides.IsDefaultOrEmpty || sides.Any(side => side?.Evaluation is null) || levels.IsDefaultOrEmpty || boundary is null)
            throw Error("Select the evaluated sides, row levels and operating-day boundary of the schedule view.");
        var context = sides[0].Evaluation.Context;
        if (sides.Any(side => side.Evaluation.Context != context)) throw Error("A schedule view shows sides evaluated under one pinned calculation context.");
        var valuationAt = context.ValuationAt;
        if (!levels.SequenceEqual(Supported.Where(levels.Contains))) throw Error("Row levels must be supported, distinct and ordered from coarse to fine.");
        if (sides.Select(side => side.Code).Distinct(StringComparer.Ordinal).Count() != sides.Length) throw Error("Each side requires a distinct code.");
        var pieces = sides.SelectMany(side => Pieces(side, boundary)).ToArray();
        if (coverage is not null) pieces = Within(pieces, coverage.From == DateOnly.MinValue ? DateTimeOffset.MinValue : boundary(coverage.From),
            coverage.To == DateOnly.MaxValue ? DateTimeOffset.MaxValue : boundary(coverage.To));
        if (!pieces.Any(piece => piece.Level == "term")) levels = [.. levels.Where(level => level != "term")];
        if (pieces.Any(piece => !levels.Contains(piece.Level))) throw Error("A side reports values at a granularity outside the selected row levels.");
        if (pieces.Where(piece => piece.Payment is not null).Select(piece => piece.Currency).Distinct().Count() > 1)
            throw Error("Net cash requires every paying side to settle in one currency.");
        var rows = ImmutableArray.CreateBuilder<ScheduleViewRow>(); var leaves = 0; var deliveredLeaves = 0;
        void Add(IEnumerable<Piece> scope, int depth, string? parent)
        {
            var level = levels[depth];
            foreach (var group in scope.GroupBy(piece => level == "term" ? "term" : level == "month" ? piece.Month : piece.Day!).OrderBy(group => group.Key, StringComparer.Ordinal))
            {
                var finer = group.Where(piece => piece.Level != level).ToArray();
                var spans = group.Where(piece => piece.Level == level).Select(piece => (piece.Start, piece.End));
                if (finer.Length > 0) spans = spans.Append((finer.Min(piece => piece.Start), finer.Max(piece => piece.End)));
                // A coarse envelope covers only the extent of the contributing windows.
                // Each scalar amount stays at its own level.
                var envelope = level == "term" || (level == "month" && independentIntervals);
                var span = envelope ? [(group.Min(piece => piece.Start), group.Max(piece => piece.End))] : spans.Distinct().ToArray();
                if (span.Length != 1) throw Error($"Values on schedule row {group.Key} disagree on its clock interval or are finer than its level.");
                var delivered = span[0].End <= valuationAt;
                rows.Add(new(group.Key, parent, level, span[0].Start, span[0].End, level == "day" ? group.Key : null, Cells(sides, group.ToArray()), delivered));
                if (finer.Length > 0) Add(finer, depth + 1, group.Key);
                else { leaves++; if (delivered) deliveredLeaves++; }
            }
        }
        Add(pieces, 0, null);
        // An independent native row can share a visual parent with finer rows and end at another instant.
        // Count the same whole contributions that are used for the split totals.
        if (independentIntervals)
        {
            leaves = pieces.Length;
            deliveredLeaves = pieces.Count(piece => piece.End <= valuationAt);
        }
        var split = deliveredLeaves > 0;
        return new(levels, rows.ToImmutable(), Cells(sides, pieces), split ? Cells(sides, [.. pieces.Where(piece => piece.End <= valuationAt)]) : null,
            split ? Cells(sides, [.. pieces.Where(piece => piece.End > valuationAt)]) : null, deliveredLeaves, leaves, valuationAt)
        {
            UnassessedDays = Unassessed(pieces),
            ProgressBasis = independentIntervals ? "native_schedule_rows_v1" : null,
            SwingRights = sides.All(s => s.SwingRights.IsEmpty) ? default : [.. sides.SelectMany(s => s.SwingRights).DistinctBy(s => s.Right)],
            Groups = sides.All(s => s.ExerciseGroups.IsEmpty) ? default : [.. sides.SelectMany(s => s.ExerciseGroups).Distinct().OrderBy(g => g.Right).ThenBy(g => g.From)]
        };
    }

    private static Piece[] Within(Piece[] pieces, DateTimeOffset from, DateTimeOffset to)
    {
        if (pieces.Any(piece => piece.Start < to && piece.End > from && (piece.Start < from || piece.End > to)))
            throw Error("A value whose window crosses the first or last gas day of this binding is not split for display.");
        return [.. pieces.Where(piece => piece.Start >= from && piece.End <= to)];
    }

    private static IEnumerable<Piece> Pieces(SideViewInput side, Func<DateOnly, DateTimeOffset> boundary)
    {
        if (string.IsNullOrWhiteSpace(side.Code) || side.Code == "trade" || side.Program is null ||
            side.Columns.IsDefaultOrEmpty || side.Columns.Any(column => string.IsNullOrWhiteSpace(column.Column) || !Enum.IsDefined(column.Measure)) ||
            side.Columns.Select(column => column.Column).Distinct(StringComparer.Ordinal).Count() != side.Columns.Length ||
            side.Scale.CompareTo(default) <= 0 || side.Coefficient.Denominator.Sign <= 0 || side.Coefficient.Numerator.IsZero)
            throw Error("Each side requires its code, its evaluated program, distinct explicit columns, a positive scale and a nonzero coefficient.");
        var evaluation = side.Evaluation; var document = side.Program.Document;
        if (evaluation.ScheduleManifest != document.ScheduleManifest || evaluation.Values.Length != document.Instructions.Length || evaluation.Contributions.IsDefaultOrEmpty)
            throw Error("A side evaluation must belong to its program and report its contributions.");
        if (evaluation.BaseScenarioId != evaluation.ScenarioId) throw Error("A schedule view shows one scenario; its base and scenario lanes must be the same.");
        var scale = Ratio(side.Scale) * side.Coefficient;
        (ReferenceKey?, ReferenceKey?, ReferenceKey?, string?, ReferenceKey?)? units = null;
        var pieces = new List<Piece>(); var recorded = new HashSet<DateOnly>(); var selectedDays = new HashSet<DateOnly>();
        ImmutableDictionary<(int Instruction, int Cell), ExactQuantity>? literals = null;
        // A recorded quantity replaces the day's shown quantity and its tags.
        (SignedRatio Quantity, int Tags) Shown(string? day, SignedRatio quantity, int tags)
        {
            if (day is null || side.Recorded is not { } days || DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture) is var date && !days.TryGetValue(date, out var record)) return (quantity, tags);
            if (!recorded.Add(date)) throw Error($"A recorded quantity for {day} must replace one shown quantity.");
            return (record.Quantity, 1 << Array.IndexOf(Tags, record.Source));
        }
        if (side.Recorded?.Values.FirstOrDefault(r => !RecordedTags.Contains(r.Source)) is { } unknown)
            throw Error($"A recorded quantity names the unknown source '{unknown.Source}'.");
        foreach (var contribution in evaluation.Contributions)
        {
            if ((uint)contribution.Instruction >= (uint)document.Instructions.Length || document.Instructions[contribution.Instruction] is not { Output.Operation: "output_guard" } guard ||
                Operand(document, guard.Inputs, "amount") is not { Output.Operation: "amount" } amount)
                throw Error("Each contribution requires one priced amount whose quantity and price can be shown.");
            var quantityRow = Operand(document, amount.Inputs, "quantity").Output.Ordinal;
            var quantities = evaluation.Values[quantityRow]; var prices = evaluation.Values[Operand(document, amount.Inputs, "price").Output.Ordinal];
            var cash = contribution.Amount;
            if (cash.Kind != "money" || cash.Presence.Length != cash.Values.Length || contribution.States.Length != cash.Values.Length)
                throw Error("Each contribution requires one amount and state per cell.");
            for (var cell = 0; cell < cash.Values.Length; cell++)
            {
                var period = guard.Output.Grid is { } grid ? document.Grids[grid].Interval(cell).OperatingDate : (DateOnly?)null;
                var periods = side.ExerciseGroups.IsEmpty ? [] : side.Periods(period ?? guard.Output.DeliveryFrom!.Value,
                    period?.AddDays(1) ?? guard.Output.DeliveryTo!.Value);
                var contingent = periods.Any(p => p.Status == "contingent") ? ContingentTag : 0;
                if (side.ReportedRows is { } reportedRows)
                {
                    var window = Interval(document, guard.Output, cell, boundary, side.MonthlyScalarRows);
                    if (window.Day is null || !reportedRows.TryGetValue(DateOnly.ParseExact(window.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture), out var heldRow) ||
                        heldRow.ReportedQuantity is not { } reportedDay || !selectedDays.Add(reportedDay.Day))
                        throw Error("Each reported day must name exactly one evaluated daily cash row.");
                    var resolvedPrice = Resolved(prices, cell, cash.Values.Length);
                    var reportedTags = 1 << Array.IndexOf(Tags, reportedDay.State);
                    var reportedPriceTags = PriceTag(resolvedPrice.Column.States[resolvedPrice.Index].Prices);
                    var reportedAmount = heldRow.Expected?.Add(heldRow.Paid).Scale(scale);
                    var reportedShown = reportedDay.Quantity is { } absolute ? new SignedRatio(absolute.NumeratorValue * scale.Numerator.Sign, absolute.DenominatorValue) : (SignedRatio?)null;
                    pieces.Add(new(side, window.Level, window.Month, window.Day, window.Start, window.End, reportedShown,
                        Ratio(resolvedPrice.Column.Values[resolvedPrice.Index]), reportedAmount?.Ratio,
                        reportedTags, reportedPriceTags, reportedTags | reportedPriceTags, guard.Output.ValueAt, cash.Currency, reportedDay.Evidence, null, periods, reportedDay));
                    continue;
                }
                var selected = ScheduleSelectedQuantity.Read(side, guard.Output, cell);
                if (selected is not null) foreach (var day in selected.Days) if (!selectedDays.Add(day)) throw Error("Each selected day must name one shown contribution.");
                if (selected?.Tags.Contains(RetainedSwingQuantityValuation.Undecided) == true) contingent = ContingentTag;
                var selectionTags = selected?.Tags.Aggregate(0, (mask, tag) => mask | 1 << Array.IndexOf(Tags, tag));
                if (cash.Presence[cell] != ScheduleCellPresence.Resolved && side.Program.EndedWholeGasDay(guard.Output, cell, evaluation.Context.ValuationAt))
                {
                    literals ??= PhysicalDeliverySchedule.ReadLiteralQuantities(side.Program, ExactRatio.One).ToImmutableDictionary(row => (row.Instruction, row.Cell), row => row.Quantity);
                    if (!literals.TryGetValue((quantityRow, cell), out var contract)) throw Error("Every shown cell requires its resolved quantity, price and amount; evaluate the side's complete term.");
                    var ended = Interval(document, guard.Output, cell, boundary, side.MonthlyScalarRows);
                    var (held, heldTags) = Shown(ended.Day, new SignedRatio(contract.NumeratorValue, contract.DenominatorValue) * scale, ContractTag);
                    pieces.Add(new(side, ended.Level, ended.Month, ended.Day, ended.Start, ended.End, selected?.NoSelectedQuantity == true ? null : held * (selected?.Fraction ?? new SignedRatio(1, 1)), null, null,
                        (selectionTags ?? heldTags) | DeliveredTag | contingent, DeliveredTag | contingent, DeliveredTag | contingent, null, null, selected?.Evidence ?? default, selected?.NoSelectedQuantity == true ? null : selected?.Selected, periods, Missing: selected?.MissingDays ?? default));
                    continue;
                }
                var (quantity, q) = Resolved(quantities, cell, cash.Values.Length); var (price, p) = Resolved(prices, cell, cash.Values.Length);
                if (cash.Presence[cell] != ScheduleCellPresence.Resolved || quantity.States[q].Quantity is not { } volume || price.States[p].Prices == SchedulePriceFacts.None)
                    throw Error("Every shown cell requires its resolved quantity, price and amount; evaluate the side's complete term.");
                if (quantity.Kind != "quantity" || price.Kind != "price" || (units ??= (quantity.Unit, price.Unit, price.Currency, price.QuoteMultiplier, cash.Currency)) !=
                    (quantity.Unit, price.Unit, price.Currency, price.QuoteMultiplier, cash.Currency))
                    throw Error("A side's shown quantities, prices and amounts must keep one exact unit, quote scale and currency.");
                var interval = Interval(document, guard.Output, cell, boundary, side.MonthlyScalarRows);
                var payment = contribution.States[cell].Kind == ComponentKind.Payment ? guard.Output.ValueAt ?? throw Error("A payment requires its value date.") : (DateTimeOffset?)null;
                var (shown, tags) = Shown(interval.Day, Ratio(quantity.Values[q]) * scale, VolumeTag(volume));
                var priceTags = PriceTag(price.States[p].Prices);
                pieces.Add(new(side, interval.Level, interval.Month, interval.Day, interval.Start, interval.End, selected?.NoSelectedQuantity == true ? null : shown * (selected?.Fraction ?? new SignedRatio(1, 1)), Ratio(price.Values[p]),
                    selected?.NoSelectedQuantity == true ? null : Ratio(cash.Values[cell]) * scale * (selected?.Fraction ?? new SignedRatio(1, 1)), (selectionTags ?? tags) | contingent, priceTags | contingent, (selectionTags ?? VolumeTag(volume)) | priceTags | contingent,
                    payment, cash.Currency, selected?.Evidence ?? default, selected?.NoSelectedQuantity == true ? null : selected?.Selected, periods, Missing: selected?.MissingDays ?? default));
            }
        }
        if (side.Recorded is { } all && all.Count != recorded.Count) throw Error("Each recorded quantity must name a day the side shows.");
        if (side.FollowedDays is { } followed && !selectedDays.SetEquals(followed.Keys)) throw Error("Selected quantities must cover exactly the days the side shows.");
        if (side.ReportedRows is { } reported && !selectedDays.SetEquals(reported.Keys))
            throw Error("Reported quantities must cover exactly the days the Side shows.");
        return pieces;
    }
    // The program's single in-range operand on a port.
    private static BookedSideInstruction Operand(BookedSideProgramDocument document, ImmutableSortedDictionary<string, ImmutableArray<int>> inputs, string port) =>
        inputs.TryGetValue(port, out var operands) && operands.Length == 1 && (uint)operands[0] < (uint)document.Instructions.Length ? document.Instructions[operands[0]] :
        throw Error("Each contribution requires one priced amount whose quantity and price can be shown.");
    // Demand resolves a cell in the scenario lane, or only in the base lane once it is paid; both lanes are one scenario here.
    // A one-value operand broadcasts to every cell.
    private static (ScheduleValueColumn Column, int Index) Resolved(ScheduleLaneColumns lanes, int cell, int cells)
    {
        foreach (var column in new[] { lanes.Scenario, lanes.Base })
        {
            var length = column.Values.Length;
            if (length != 1 && length != cells || column.States.Length != length || column.Presence.Length != length)
                throw Error("A shown operand requires one value or one value per contribution cell.");
            var index = length == 1 ? 0 : cell;
            if (column.Presence[index] == ScheduleCellPresence.Resolved) return (column, index);
        }
        throw Error("Every shown cell requires its resolved quantity, price and amount; evaluate the side's complete term.");
    }
    private static (string Level, string Month, string? Day, DateTimeOffset Start, DateTimeOffset End) Interval(BookedSideProgramDocument document, ScheduleDefinitionRow row, int cell, Func<DateOnly, DateTimeOffset> boundary,
        bool monthlyScalarRows)
    {
        if (row.Grid is { } grid)
        {
            if (monthlyScalarRows) throw Error("A monthly scalar projection requires a scalar window.");
            var interval = document.Grids[grid].Interval(cell); var day = interval.OperatingDate;
            if (interval.Start != boundary(day) || interval.End != boundary(day.AddDays(1)))
                throw Error("A shown grid cell must cover exactly one operating day on the selected boundary.");
            return ("day", Month(day), day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), interval.Start, interval.End);
        }
        if (row.DeliveryFrom is not { } from || row.DeliveryTo is not { } to) throw Error("A scalar contribution requires its delivery window.");
        var oneMonth = Month(from) == Month(to.AddDays(-1));
        if (monthlyScalarRows && !oneMonth) throw Error("A monthly scalar window must stay within one operating month.");
        var level = !monthlyScalarRows && to == from.AddDays(1) ? "day" : oneMonth ? "month" : "term";
        return (level, Month(from), level == "day" ? from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : null, boundary(from), boundary(to));
    }
    private static ImmutableDictionary<string, ScheduleViewCell> Cells(ImmutableArray<SideViewInput> sides, IReadOnlyCollection<Piece> scope)
    {
        var cells = ImmutableDictionary.CreateBuilder<string, ScheduleViewCell>(StringComparer.Ordinal);
        foreach (var side in sides)
        {
            var own = scope.Where(piece => ReferenceEquals(piece.Side, side)).ToArray();
            foreach (var (column, measure) in side.Columns)
            {
                var key = side.Code + "." + column;
                if (own.Length == 0) { cells.Add(key, new(null, [])); continue; }
                // Delivered gas days have no price or amount: a coarser amount holds only the priced days, tagged as those are.
                var priced = own.Where(piece => piece.Amount is not null).ToArray(); var tagged = priced.Length > 0 ? priced : own;
                ScheduleViewCell cell = measure switch
                {
                    ScheduleViewMeasure.Quantity => new(own.Any(piece => piece.Quantity is not null) ? ExactNumberText.Format(Sum(own.Where(piece => piece.Quantity is not null), piece => piece.Quantity!.Value)) : null, Names(own, piece => piece.QuantityTags)),
                    ScheduleViewMeasure.Price => new(priced.Length == own.Length && own.Select(piece => piece.Price).Distinct().Count() == 1 ? ExactNumberText.Format(own[0].Price!.Value) : null, Names(tagged, piece => piece.PriceTags)),
                    _ => new(priced.Length > 0 ? ExactNumberText.Format(Sum(priced, piece => piece.Amount!.Value)) : null, Names(tagged, piece => piece.AmountTags))
                };
                if (own.Any(p => !p.QuantityEvidence.IsDefault) && measure != ScheduleViewMeasure.Price)
                    cell = cell with { QuantityEvidence = [.. own.SelectMany(p => p.QuantityEvidence.IsDefault ? [] : p.QuantityEvidence).Distinct()] };
                if (measure == ScheduleViewMeasure.Quantity && own.All(p => p.SourceQuantity is not null))
                    cell = cell with { QuantityPart = side.Part?.QuantityBasis, SourceQuantity = ExactNumberText.Format(Sum(own, p => p.SourceQuantity!.Value)) };
                cells.Add(key, WithPeriods(cell with { UnassessedDays = Unassessed(own) }, measure == ScheduleViewMeasure.Quantity ? own : tagged));
            }
        }
        var cash = scope.Where(piece => piece.Payment is not null).ToArray();
        var knownCash = cash.Where(piece => piece.Amount is not null).ToArray();
        var payments = cash.Select(piece => piece.Payment!.Value).Distinct().ToArray();
        cells.Add(NetCash, WithPeriods(new(knownCash.Length == 0 ? null : ExactNumberText.Format(Sum(knownCash, piece => piece.Amount!.Value)), Names(cash, piece => piece.AmountTags)) { UnassessedDays = Unassessed(cash) }, cash));
        cells.Add(PaymentAt, new(payments.Length == 1 ? payments[0].ToString("O", CultureInfo.InvariantCulture) : null, []));
        return cells.ToImmutable();
    }
    private static ScheduleViewCell WithPeriods(ScheduleViewCell cell, Piece[] pieces) =>
        pieces.All(p => p.Periods.IsEmpty) ? cell : cell with { ExercisePeriods = [.. pieces.SelectMany(p => p.Periods).Distinct().OrderBy(p => p.Right).ThenBy(p => p.From)] };
    private static int Unassessed(IEnumerable<Piece> pieces) => pieces
        .SelectMany(piece => piece.Reported is { State: ReportedDayQuantity.Unassessed } d ? [(d.SourceSlot, d.Day)] :
            piece.Missing.IsDefaultOrEmpty ? Enumerable.Empty<(int, DateOnly)>() : piece.Missing.Select(m => (m.SourceSlot, m.Day))).Distinct().Count();
    private static SignedRatio Sum(IEnumerable<Piece> pieces, Func<Piece, SignedRatio> value) => SignedRatio.Sum(pieces.Select(value));
    private static ImmutableArray<string> Names(IEnumerable<Piece> pieces, Func<Piece, int> tags)
    { var mask = pieces.Aggregate(0, (all, piece) => all | tags(piece)); return [.. Tags.Where((_, n) => (mask & 1 << n) != 0)]; }
    private static int VolumeTag(VolumeState state) => 1 << (state switch
    {
        VolumeState.Contractual => 0,
        VolumeState.Forecast => 1,
        VolumeState.Metered => 2,
        VolumeState.Estimated => 7,
        _ => throw Error("A shown quantity requires a supported volume state.")
    });
    private static int PriceTag(SchedulePriceFacts facts)
    {
        if (((int)facts & ~63) != 0) throw Error("A shown price requires supported price facts.");
        return PriceTags.Where(tag => (facts & tag.Fact) != 0).Aggregate(0, (mask, tag) => mask | 1 << tag.Tag);
    }
    private static string Month(DateOnly date) => date.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    private static SignedRatio Ratio(ExactDecimal value) => new(value.ScaledValue, ExactDecimal.WorkingScale);
    private static SignedRatio Ratio(ScheduleNumber value) => new(value.Numerator, value.Denominator);
    private static MarketDataException Error(string message) => new("schedule_view", message);
}
