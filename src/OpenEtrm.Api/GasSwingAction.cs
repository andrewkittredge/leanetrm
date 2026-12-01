using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

public sealed record GasSwingPrepareRequest(FuturesReadRequest Context, Guid ReadContextId, Guid TradeId, Guid InstrumentId,
    int ExpectedRevision, Guid OperationId, int Right, DateOnly FirstDay, DateOnly LastDay, string Decision, string? Quantity,
    string ExercisingParty, string SubmittedAt, string EffectiveAt, string Evidence)
{
    internal FuturesReadRequest RetainedContext() => Context is { KnowledgeMode: "current", ContextId: null } && ReadContextId != Guid.Empty
        ? Context with { KnowledgeMode = "retained", ContextId = ReadContextId }
        : throw new MarketDataException("swing_election", "Select the working trade and the retained read in which its elections were opened.");
}

public sealed record GasSwingActionDay(DateOnly Day, DateTimeOffset ExerciseAt, Guid? Head, string? ElectedQuantity, Guid? EffectiveRevision, string? Evidence, string State);
public sealed record GasSwingAction(bool Allowed, string? Reason, Guid TradeId, Guid InstrumentId, int ExpectedRevision, Guid? ReadContextId,
    int Right, string Holder, string PlanningStep, string DailyMinimum, string DailyMaximum, string ReferenceQuantity,
    ImmutableArray<SwingPeriodReport> Periods, ImmutableArray<GasSwingActionDay> Days)
{
    internal WriteAuthority? Admission { get; init; }
    // Every day's expected head: the native writer compares the whole right's, including days another binding governs.
    internal ImmutableArray<GasSwingExpectedHead> Heads { get; init; } = [];
    public SwingPeriodLabels? PeriodLabels { get; init; }
    public string Label => "Record swing election";
    public string PreparePath => "/api/gas/swing/prepare";
    public string RecordPath => "/api/gas/swing/record";
    public ImmutableArray<TicketChoice> Decisions => [new("elect", "Elect a quantity"), new("withdraw", "Withdraw an election")];
    public ImmutableArray<TicketChoice> Parties => [new(Holder, Holder == "us" ? "Us" : "Counterparty")];

    // A binding acts on the swing days it governs and their periods (D500), under its stated share of a period an amendment cut
    // (D503) or the one budget of a period it shares, with every binding's days and elections in it (D508); one that governs
    // none of them has no action.
    internal static async Task<GasSwingAction?> Read(NpgsqlConnection c, PreviewDatabase database, GasCompositionExecution execution,
        InputFrame frame, int revision, string? reason, WriteAuthority? authority, CancellationToken ct)
    {
        var coverage = execution.Coverage;
        if (!execution.SwingRights.Single().Days.Any(day => coverage?.Contains(day.Day) != false)) return null;
        if (reason is null)
        {
            if (authority is null) throw new PreviewDeniedException();
            authority = await authority.Admit(c, ct);
            database.RegisterCommitAdmission(c, authority);
        }
        var term = execution.Terms.SwingRights!.Value.Single();
        var facts = await GasSwingStore.Read(c, database, execution.TradeId, execution.InstrumentId, ct);
        var held = GasSwingStore.Facts(execution, facts);
        var right = execution.SwingRights.Single().Governed(coverage, held.Periods, held.Shared)!;
        var unit = execution.SwingQuantityUnit(right.Ordinal);
        var reference = execution.Terms.PhysicalSides.Single(s => s.Code == term.Side).Quantity!;
        var size = ExactQuantity.FromQuantity(new(ExactDecimal.Parse(reference), unit));
        ImmutableArray<SwingElection> governed = [.. held.Elections.Where(e => coverage?.Contains(e.Day) != false)];
        var own = SwingFeasibility.Independent(right, held.Shared);
        var budget = own.Days.IsEmpty ? [] : SwingFeasibility.Resolve(own, size, [.. governed.Where(e => !held.Shared.Any(s => s.Holds(e.Day)))], frame.At);
        if (!held.Shared.IsEmpty)
        {
            var peers = await SharedDays(c, database, execution, held.Shared, ct);
            budget = [..budget,..held.Shared.Where(s=>right.Days.Any(d=>s.Holds(d.Day))).Select(s=>SwingFeasibility.Joint(right,s,
                right.Days.Where(d=>s.Holds(d.Day)).Concat(peers.Days.Where(d=>s.Holds(d.Day))),
                governed.Where(e=>s.Holds(e.Day)).Concat(peers.Elections.Where(e=>s.Holds(e.Day))),size,frame.At).Budget)];
        }
        var states = budget.SelectMany(period => period.AssessedDays()).ToDictionary(d => d.Decision.Day.Day, d => d.State);
        var elections = facts.GetProperty("elections").EnumerateArray().ToDictionary(e => DateWorkspace.Date(e.Text("day")));
        var heads = facts.GetProperty("heads").EnumerateArray().ToArray();
        var days = heads.Where(h => coverage?.Contains(DateWorkspace.Date(h.Text("day"))) != false).Select(h =>
        {
            var day = DateWorkspace.Date(h.Text("day"));
            var elected = elections.TryGetValue(day, out var e);
            return new GasSwingActionDay(day, h.Instant("exerciseAt"), h.GetProperty("revisionId").Deserialize<Guid?>(), elected ? e.OptionalText("quantity") : null,
                elected ? e.Id("revisionId") : null, elected ? e.Text("evidence") : null, states[day]);
        }).ToImmutableArray();
        return new(reason is null, reason, execution.TradeId, execution.InstrumentId, revision, reason is null ? frame.ContextId : null, right.Ordinal,
            term.Holder, term.PlanningStep, term.DailyMinimum, term.DailyMaximum, reference, [.. budget.Select(p => SwingPeriodReport.FromBudget(p))], days)
        {
            Admission = reason is null ? authority : null,
            PeriodLabels = SwingPeriodLabels.From(term),
            Heads = [.. heads.Select(h => new GasSwingExpectedHead(h.Text("day"), h.GetProperty("revisionId").Deserialize<Guid?>()))]
        };
    }

    // The other bindings' days and elections of the periods a binding shares (D508), read as its own are, in its unit, which a
    // shared budget requires them to restate.
    static async Task<(ImmutableArray<SwingDay> Days, ImmutableArray<SwingElection> Elections)> SharedDays(NpgsqlConnection c,
        PreviewDatabase database, GasCompositionExecution execution, ImmutableArray<SharedSwingPeriod> shared, CancellationToken ct)
    {
        var days = ImmutableArray.CreateBuilder<SwingDay>(); var elections = ImmutableArray.CreateBuilder<SwingElection>();
        foreach (var peer in (await GasPositions.Read(c, database.Manifest, [], [], ct, trade: execution.TradeId))
            .Where(p => p.Binding != execution.InstrumentId && shared.Any(s => s.Bindings.Contains(p.Binding))))
        {
            var facts = await GasSwingStore.Read(c, database, execution.TradeId, peer.Binding, ct);
            bool Held(DateOnly day) => peer.Coverage?.Contains(day) != false && shared.Any(s => s.Bindings.Contains(peer.Binding) && s.Holds(day));
            days.AddRange(facts.GetProperty("heads").EnumerateArray().Select(h => new SwingDay(DateWorkspace.Date(h.Text("day")), h.Instant("exerciseAt")))
                .Where(d => Held(d.Day)));
            elections.AddRange(GasSwingStore.Facts(execution, facts).Elections.Where(e => Held(e.Day)));
        }
        return (days.ToImmutable(), elections.ToImmutable());
    }

    internal sealed record WriteAuthority(Guid Catalog, DateTimeOffset Until) : ICommitAdmission
    {
        internal async Task<WriteAuthority> Admit(NpgsqlConnection c, CancellationToken ct)
        {
            await using var q = ScheduleStore.Command(c, "SELECT least($2,deadline) FROM security.gas_swing_write_until($1) AS deadline WHERE clock_timestamp()<least($2,deadline)", Catalog, Until);
            if (await q.ExecuteScalarAsync(ct) is not DateTime deadline) throw new PreviewDeniedException();
            return this with { Until = new DateTimeOffset(deadline) };
        }

        public async Task RequireCommit(NpgsqlConnection c, CancellationToken ct) => _ = await Admit(c, ct);
    }

    internal static async Task<WriteAuthority?> CaptureDeadline(NpgsqlConnection c, Guid catalog, CancellationToken ct)
    {
        // A working ticket can learn whether its binding has swing only after the
        // bound reads. Pin the original grant limits without claiming a write.
        await using var capture = ScheduleStore.Command(c, """
            WITH initial AS MATERIALIZED (
                SELECT least(security.authority_until('AmendTrade'),security.authority_until('ReadMarketData'),
                             security.authority_until('ReadTrades')) AS until_at)
            SELECT until_at FROM initial WHERE clock_timestamp()<until_at
            """);
        return await capture.ExecuteScalarAsync(ct) is DateTime until ? new(catalog, new DateTimeOffset(until)) : null;
    }

    internal static async Task RequireAuthority(NpgsqlConnection c, WriteAuthority authority, Guid trade, Guid binding, CancellationToken ct)
    {
        await GasSwingStore.RequireScope(c, authority.Catalog, trade, binding, ct);
        await authority.RequireCommit(c, ct);
    }

    internal GasSwingRecordRequest Build(GasSwingPrepareRequest request)
    {
        _ = request.RetainedContext();
        if (!Allowed || request.TradeId != TradeId || request.InstrumentId != InstrumentId || request.ExpectedRevision != ExpectedRevision ||
            request.ReadContextId != ReadContextId || request.OperationId == Guid.Empty || request.Right != Right)
            throw new MarketDataException("swing_election_conflict", "Refresh the exact swing right and trade revision.");
        var first = Days.IndexOf(Days.FirstOrDefault(d => d.Day == request.FirstDay)!);
        var last = Days.IndexOf(Days.FirstOrDefault(d => d.Day == request.LastDay)!);
        TicketFieldException Invalid(string field, string message, int row) => new("swing_election", message, null, field) { TermRow = row, TermSection = "swingElections" };
        if (first < 0) throw Invalid("firstDay", "Choose the first saved gas day.", 0);
        if (last < first) throw Invalid("lastDay", "Choose a saved last gas day at or after the first.", last < 0 ? first : last);
        if (request.Decision is not ("elect" or "withdraw") || (request.Decision == "elect") != (request.Quantity is not null))
            throw Invalid("quantity", "Choose an explicit quantity or withdrawal.", first);
        if (request.Quantity is { } entered)
        {
            try
            {
                if (entered.StartsWith('-')) throw Invalid("quantity", "Enter a nonnegative quantity.", first);
                var qty = ExactDecimal.Parse(entered);
                if (qty.CompareTo(ExactDecimal.Parse(DailyMinimum)) < 0 || qty.CompareTo(ExactDecimal.Parse(DailyMaximum)) > 0)
                    throw Invalid("quantity", "The quantity is outside the retained daily limits.", first);
            }
            catch (MarketDataException e) when (e is not TicketFieldException) { throw Invalid("quantity", e.Message, first); }
        }
        if (request.ExercisingParty != Holder) throw Invalid("exercisingParty", "Choose the contractual holder.", first);
        var evidence = request.Evidence?.Trim(' ');
        if (string.IsNullOrWhiteSpace(evidence) || evidence.EnumerateRunes().Count() > 500)
            throw Invalid("evidence", "Supply evidence of 1 to 500 characters.", first);
        if (!GasExerciseAction.TryInstant(request.SubmittedAt, out var submitted)) throw Invalid("submittedAt", "Enter an explicit UTC instant with at most six fractional digits.", first);
        if (!GasExerciseAction.TryInstant(request.EffectiveAt, out var effective) || effective < submitted)
            throw Invalid("effectiveAt", "Enter an explicit UTC instant at or after submission, with at most six fractional digits.", first);
        var rows = ImmutableArray.CreateBuilder<GasSwingElectionInput>();
        for (var i = first; i <= last; i++)
        {
            var day = Days[i];
            if (effective > day.ExerciseAt) throw Invalid("effectiveAt", "The effective instant is after the election deadline.", i);
            rows.Add(new(Day(day.Day), request.Quantity, Holder, request.SubmittedAt, request.EffectiveAt, evidence));
        }
        var command = new GasSwingRecordRequest(request.Context, TradeId, InstrumentId, ExpectedRevision, request.OperationId, Right, Heads, rows.ToImmutable());
        GasSwingStore.RequireTransportSize(command);
        return command;
    }

    static string Day(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
