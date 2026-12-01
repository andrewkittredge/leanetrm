using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FuturesMarginCorrectionDue(Guid OccurrenceId, string DueAt);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FuturesMarginRunRequest(Guid OperationId, Guid TradeId, Guid BindingId, int ExpectedRevision, int ExpectedMarginRevision,
    Guid ContextId, string AsOf, Guid ThroughOccurrence, string Implementation, ImmutableArray<FuturesMarginCorrectionDue> CorrectionDue, string PreviewHash);
internal sealed record FuturesMarginReview(FuturesMarginTrajectory Plan, string Hash, int TradeRevision, int MarginRevision,
    [property: JsonIgnore] Guid Catalog, [property: JsonIgnore] DateTimeOffset AuthorityUntil) : ICommitAdmission
{
    [JsonIgnore] internal JsonElement? Continuation { get; init; }
    [JsonIgnore] internal JsonElement? PhysicalPrincipal { get; init; }
    internal JsonElement Details()
    {
        var fields = JsonSerializer.SerializeToElement(Plan, LifecycleNative.Json).EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
        fields.Add("marginRows", JsonSerializer.SerializeToElement(Plan.Steps.Select(step => new
        {
            at = LifecycleNative.Instant(step.Occurrence.At),
            exactVariation = step.ExactVariation.ToExactString(),
            variation = step.Variation.Amount.ToString(),
            adjustment = step.Adjustment.ToExactString(),
            dueAt = step.AdjustmentDue is { } due ? LifecycleNative.Instant(due) : null,
            currency = step.Variation.Currency.Code
        }), LifecycleNative.Json));
        if (PhysicalPrincipal is { } principal) fields.Add("physicalPrincipal", principal);
        return JsonSerializer.SerializeToElement(fields, LifecycleNative.Json);
    }
    public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT settlement_data.require_futures_margin_preview($1,$2)", Catalog, AuthorityUntil);
        await command.ExecuteNonQueryAsync(ct);
    }
}

// The action coordinator accepts selection/review coordinates only. It derives
// prices, quantities and cash operands from native holdings and official facts.
internal static class FuturesMarginCoordinator
{
    private sealed record ReadAdmission(Guid Catalog, Guid Trade, Guid Binding, DateTimeOffset Until) : ICommitAdmission
    {
        public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
        {
            await using var command = ScheduleStore.Command(connection, "SELECT settlement_data.require_futures_margin_selected_preview($1,$2,$3,$4)", Catalog, Trade, Binding, Until);
            await command.ExecuteNonQueryAsync(ct);
        }
    }
    internal const string Version = "native_futures_margin_journal_v1";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    internal static async Task<FuturesMarginReview> Preview(NpgsqlConnection connection, PreviewDatabase database, JsonElement body, CancellationToken ct)
    {
        var request = ReadRequest(body); var catalog = database.Manifest.CatalogId;
        await using var capture = ScheduleStore.Command(connection, "SELECT settlement_data.futures_margin_selected_preview_authority($1,$2,$3)", catalog, request.TradeId, request.BindingId);
        var until = new DateTimeOffset((DateTime)(await capture.ExecuteScalarAsync(ct))!);
        database.RegisterCommitAdmission(connection, new ReadAdmission(catalog, request.TradeId, request.BindingId, until));
        var at = TradingInstant.Parse(request.AsOf, "futures_margin_input");
        var correctionDue = request.CorrectionDue.ToImmutableDictionary(d => d.OccurrenceId, d => TradingInstant.Parse(d.DueAt, "futures_margin_correction_due"));
        FuturesMarginReview prepared;
        // The publication needs these exact inputs after the review savepoint
        // releases its temporary bindings.
        var context = (await new KnowledgeResolver(catalog).Read(connection, request.ContextId, ct)).Context;
        await using (var savepoint = ScheduleStore.Command(connection, "SAVEPOINT futures_margin_review")) await savepoint.ExecuteNonQueryAsync(ct);
        try
        {
            await PinnedContext.BindExact(connection, catalog, context, ct);
            await TradingContext.Bind(connection, catalog, context, at, ct);
            await using var native = ScheduleStore.Command(connection,
                "SELECT settlement_data.read_futures_margin_state($1,$2,$3,$4,$5)::text", catalog, request.TradeId, request.BindingId, request.ContextId, at);
            var envelope = JsonSerializer.Deserialize<JsonElement>((string)(await native.ExecuteScalarAsync(ct))!);
            if (!envelope.GetProperty("available").GetBoolean()) throw Error("futures_margin_unavailable", "Select an exact visible adopted holding.");
            var data = await database.Read(connection, ct, selectedRevision: envelope.GetProperty("market").Id("definition_revision_id"),
                observationIds: [], includeCalendarDays: false, observationScope: ObservationReadScope.ExactPins);
            var frame = new InputFrame(Guid.NewGuid(), "Margin review", at, DateWorkspace.Date(context.EffectiveOn), [],
                ImmutableDictionary<string, ImmutableArray<Guid>>.Empty, request.ContextId);
            var snapshot = MarketSnapshotBinding.Bind(data.Snapshot(frame), request.ContextId, SchedulePreview.ParseAt(context.KnownAt));
            var store = new FuturesStore(database); var books = await store.Books(connection, ct);
            var selected = await store.ReadTrades(connection, data, books, [], [], ct, trades: ImmutableHashSet.Create(request.TradeId));
            var trade = selected.Trades.SingleOrDefault() ?? throw Error("futures_margin_unavailable", "The adopted holding is unavailable.");
            var binding = trade.Instruments.SingleOrDefault(b => b.Id == request.BindingId) ?? throw Error("futures_margin_unavailable", "The held binding is unavailable.");
            var execution = FuturesExecution.Require(binding); var market = execution.MarketBinding;
            var accepted = await FuturesMarginStore.Read(connection, catalog, data, frame, snapshot, trade, binding.Id, ct);
            if (accepted.PhysicalAdmission is { } physical) database.RegisterCommitAdmission(connection, physical);
            var policy = accepted.History.Terms.Policy;
            var required = market.Instrument.RequiredMarginOccurrences(trade, binding.Id, policy, snapshot, request.ThroughOccurrence, accepted.History);
            if (required.Any(o => o.At < envelope.GetProperty("origin").Instant("effective_at")))
                throw Error("futures_margin_continuity", "A required settlement precedes this held revision; qualify its prior-quantity continuity before applying margin.");
            var facts = await FuturesMarginSources.Read(connection, database, data, frame, context, market, policy, required, ct);
            var plan = market.Instrument.PlanMarginTrajectory(trade, binding.Id, policy, snapshot, request.ThroughOccurrence, facts, accepted.History, correctionDue);
            var principal = await GasFuturesDeliveryStore.PrincipalReview(connection, database, frame, snapshot, plan, ct);
            // Hash the selected financial target. An acknowledgement of an
            // already-recorded fact neither reapplies cash nor resets today's
            // state. Exact source identities and due choices remain reviewed.
            var review = new
            {
                version = Version,
                tradeId = trade.Id,
                trade.BookId,
                bindingId = binding.Id,
                quantity = binding.Quantity.Amount.ToString(),
                binding.Quantity.Specification,
                execution = execution.ExecutionPrice.Value.ToString(),
                execution.ExecutedAt,
                market.Contract.Key,
                policyId = policy.Id,
                policy.Revision,
                at,
                request.ThroughOccurrence,
                due = request.CorrectionDue.OrderBy(d => d.OccurrenceId).Select(d => new { d.OccurrenceId, At = correctionDue[d.OccurrenceId] }),
                steps = plan.Steps.Select(s => new
                {
                    s.Occurrence.Id,
                    s.Occurrence.At,
                    s.Occurrence.Phase,
                    basis = s.PreviousBasis.ToExactString(),
                    s.Evidence.Observation,
                    s.Evidence.KnownAt,
                    exact = s.ExactVariation.ToExactString(),
                    total = s.Variation.Amount.ToString()
                })
            };
            var reviewed = principal.Continuation is { } continuation ? JsonSerializer.Serialize(new { margin = review, continuation }, Json) : JsonSerializer.Serialize(review, Json);
            var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(reviewed)));
            prepared = new(plan, hash, accepted.TradeRevision, accepted.MarginRevision, catalog, until)
            { Continuation = principal.Continuation, PhysicalPrincipal = principal.Details };
        }
        finally
        {
            await using var restore = ScheduleStore.Command(connection, "ROLLBACK TO SAVEPOINT futures_margin_review; RELEASE SAVEPOINT futures_margin_review");
            await restore.ExecuteNonQueryAsync(CancellationToken.None);
        }
        await prepared.RequireCommit(connection, ct);
        return prepared;
    }

    internal static async Task<FuturesMarginWrite> Determine(NpgsqlConnection connection, PreviewDatabase database, JsonElement body, CancellationToken ct)
    {
        var request = ReadRequest(body); var catalog = database.Manifest.CatalogId;
        await using var capture = ScheduleStore.Command(connection, "SELECT settlement_data.futures_margin_delivery_authority($1,$2,$3)",
            catalog, request.TradeId, request.BindingId);
        var until = new DateTimeOffset((DateTime)(await capture.ExecuteScalarAsync(ct))!);
        await using var status = ScheduleStore.Command(connection, "SELECT settlement_data.futures_delivery_run_status($1,$2,$3::jsonb)::text",
            catalog, request.OperationId, body.GetRawText());
        if (await status.ExecuteScalarAsync(ct) is string previous)
        {
            var retained = JsonSerializer.Deserialize<JsonElement>(previous); var retainedContinuation = retained.GetProperty("continuation");
            return new(catalog, request.OperationId, "determine", body.Clone(), until, retained.GetProperty("outcome").Clone())
            { DeliveryCommand = true, Continuation = retainedContinuation.ValueKind == JsonValueKind.Null ? null : retainedContinuation.Clone() };
        }
        var prepared = await Preview(connection, database, body, ct);
        if (request.PreviewHash != prepared.Hash) throw Error("futures_margin_stale_review", "Settlement sources or reviewed terms changed; review the exact proposal again.");
        var steps = prepared.Plan.Steps.Select(s => new
        {
            occurrenceId = s.Occurrence.Id,
            previousDeterminationId = s.PreviousDetermination,
            sourceObservationId = s.Evidence.Observation.Id,
            previousBasis = s.PreviousBasis.ToExactString(),
            exactVariation = s.ExactVariation.ToExactString(),
            roundedTotal = s.Variation.Amount.ToString(),
            adjustment = s.Adjustment.ToExactString(),
            adjustmentDue = s.AdjustmentDue is { } due ? NativeInstant(due) : null,
            noChange = s.NoChange
        });
        await using var command = ScheduleStore.Command(connection, "SELECT settlement_data.determine_futures_margin($1,$2::jsonb,$3::jsonb,$4::jsonb)::text",
            catalog, body.GetRawText(), JsonSerializer.Serialize(steps, Json), prepared.Continuation is { } continuation ? continuation.GetRawText() : DBNull.Value);
        var outcome = JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
        return new(catalog, request.OperationId, "determine", body.Clone(), until, outcome) { DeliveryCommand = true, Continuation = prepared.Continuation };
    }

    private static FuturesMarginRunRequest ReadRequest(JsonElement body)
    {
        FuturesMarginRunRequest request;
        try { request = body.Deserialize<FuturesMarginRunRequest>(Json) ?? throw new JsonException(); }
        catch (JsonException error) { throw new MarketDataException("futures_margin_input", "Supply the explicit supported margin selection and review fields.", error); }
        if (request.OperationId == Guid.Empty || request.TradeId == Guid.Empty || request.BindingId == Guid.Empty || request.ContextId == Guid.Empty ||
            request.ThroughOccurrence == Guid.Empty || request.ExpectedRevision <= 0 || request.ExpectedMarginRevision <= 0 || request.Implementation != Version ||
            request.CorrectionDue.IsDefault || request.CorrectionDue.Any(d => d is null || d.OccurrenceId == Guid.Empty) ||
            request.CorrectionDue.Select(d => d.OccurrenceId).Distinct().Count() != request.CorrectionDue.Length ||
            request.PreviewHash is not { Length: 64 } || request.PreviewHash.Any(c => !char.IsAsciiHexDigitLower(c)))
            throw Error("futures_margin_input", "Select exact scope, positive expected revisions, explicit corrections and a retained preview hash.");
        _ = TradingInstant.Parse(request.AsOf, "futures_margin_input");
        return request;
    }
    private static MarketDataException Error(string code, string message) => new(code, message);
    private static string NativeInstant(DateTimeOffset at)
    {
        if (!TradingInstant.IsSupported(at)) throw Error("futures_margin_instant", "Retain an exact supported UTC microsecond instant.");
        return at.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture);
    }
}
