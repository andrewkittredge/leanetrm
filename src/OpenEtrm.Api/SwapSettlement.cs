using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.Rates;

namespace OpenEtrm.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapSettlementPreviewRequest(FuturesReadRequest Context, Guid TradeId,
    [property: System.Text.Json.Serialization.JsonRequired] int ExpectedRevision,
    [property: System.Text.Json.Serialization.JsonRequired] int MembershipOrdinal,
    [property: System.Text.Json.Serialization.JsonRequired] int PaymentOrdinal, ReferenceKey Currency,
    [property: System.Text.Json.Serialization.JsonRequired] int DecimalPlaces, string RoundingPolicy);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapSettlementDetermineRequest(SwapSettlementPreviewRequest Preview, Guid OperationId,
    [property: System.Text.Json.Serialization.JsonRequired] int ExpectedVersion, string PreviewHash,
    string DuePolicy, string RecognitionPolicy, string CorrectionPolicy, string? CorrectionDueAt);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapCashRequest(FuturesReadRequest Context, Guid TradeId, Guid OperationId,
    [property: System.Text.Json.Serialization.JsonRequired] int ExpectedRevision,
    [property: System.Text.Json.Serialization.JsonRequired] int ExpectedVersion,
    Guid DeterminationId, string Amount, ReferenceKey Currency, string EffectiveAt, string Reference, Guid? ReversesId);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapSettlementReadRequest(FuturesReadRequest Context, Guid TradeId, int? Revision, string DuePolicy, string RecognitionPolicy);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record SwapPnlRequest(FuturesReadRequest Opening, FuturesReadRequest Closing, ImmutableArray<Guid> TradeIds,
    ImmutableArray<Guid> BookIds, string ContractChanges, string DuePolicy, string RecognitionPolicy);
internal sealed record SwapPnlCash(DateTimeOffset At, ExactMoney Amount);
internal sealed record SwapPnlHolding(Guid TradeId, Guid BookId, string ContractToken, SwapLifecycleValue Value, ImmutableArray<SwapPnlCash> Cash)
{
    public JsonElement Row { get; init; }
    public SwapLifecycleValue? PriorTermsAtClosing { get; init; }
}
internal sealed record SwapPnlSide(DateTimeOffset At, ImmutableArray<SwapPnlHolding> Holdings)
{
    public ImmutableDictionary<Guid, Guid> VisibleBooks { get; init; } = ImmutableDictionary<Guid, Guid>.Empty;
}

public sealed partial class SwapStore
{
    public async Task<object> SettlementPreview(NpgsqlConnection connection, PreviewData data, InputFrame frame,
        SwapSettlementPreviewRequest request, CancellationToken ct)
    {
        var prepared = await PrepareSettlement(connection, data, frame, request, ct);
        return new
        {
            expectedRevision = request.ExpectedRevision,
            calculation = SettlementValue(prepared.Calculation, prepared.Completion),
            prepared.PreviewHash,
            settlement = prepared.State,
            expectedVersion = prepared.State.GetProperty("version").GetInt32(),
            previousTotal = prepared.PreviousTotal.Amount.ToString(),
            proposedContribution = prepared.Contribution.Amount.ToString(),
            isCorrection = prepared.PreviousId is not null,
            prepared.InputsChanged
        };
    }

    private sealed record SettlementPrepared(SwapPaymentCalculation Calculation, JsonElement State, Guid ContextId,
        string ContractHash, string InputHash, string PreviewHash, SwapPeriodCompletion Completion, bool Discounting,
        Guid? PreviousId, Money PreviousTotal, Money Contribution, bool InputsChanged);
    private static string SettlementHash(object value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, RiskJobs.Json)));
    private async Task<SettlementPrepared> PrepareSettlement(NpgsqlConnection connection, PreviewData data, InputFrame frame,
        SwapSettlementPreviewRequest request, CancellationToken ct)
    {
        var rows = await Rows(connection, request.TradeId, ct);
        if (rows.IsEmpty) throw Error("swap_trade", "This trade is unavailable in the selected context.");
        var row = rows[^1];
        if (row.Number("revision") != ExactDecimal.Parse(request.ExpectedRevision.ToString(CultureInfo.InvariantCulture)))
            throw Error("swap_revision_conflict", "Reload the selected trade head before calculating settlement.");
        (data, frame) = await ScheduledMarket(connection, data, frame, row.Id("definition_revision_id"), ct);
        var terms = Terms(data, row, frame.Id);
        var resolved = await ResolveRetained(connection, data, frame, terms, row.Id("instrument_id"), row.Id("fixed_side_id"), row.Id("floating_side_id"), ct);
        if (request.MembershipOrdinal < 0 || request.MembershipOrdinal >= resolved.Instrument.Sides.Length ||
            resolved.Instrument.Sides[request.MembershipOrdinal].Side.GenerateSchedule() is not SidePaymentSchedule schedule ||
            request.PaymentOrdinal < 0 || request.PaymentOrdinal >= schedule.Payments.Length)
            throw Error("settlement_occurrence", "Select an exact contractual payment.");
        var plan = schedule.Payments[request.PaymentOrdinal];
        var completion = (SettlementCompletions(resolved.Instrument)).Single(c => c.MembershipOrdinal == request.MembershipOrdinal && c.DeliveryFrom == plan.DeliveryFrom && c.DeliveryTo == plan.DeliveryTo);
        var currency = One(data.References["currencies"].Where(c => c.Text("code") == plan.Currency.Code));
        if (request.DecimalPlaces != int.Parse(currency.Text("display_minor_units"), CultureInfo.InvariantCulture))
            throw Error("settlement_rounding", "Pin the selected exact currency revision's contractual minor-unit precision.");
        var state = await SettlementState(connection, request.TradeId, ct);
        var existing = state.GetProperty("occurrences").EnumerateArray().SingleOrDefault(o =>
            o.GetProperty("membership_ordinal").GetInt32() == request.MembershipOrdinal &&
            Date(o.Text("delivery_from")) == plan.DeliveryFrom && Date(o.Text("delivery_to")) == plan.DeliveryTo);
        var key = new PaymentOccurrenceKey(request.TradeId, existing.ValueKind == JsonValueKind.Undefined ? row.Id("binding_id") : existing.Id("origin_binding_id"),
            request.MembershipOrdinal, plan.DeliveryFrom, plan.DeliveryTo);
        var rounding = new SwapSettlementRounding(request.Currency, request.DecimalPlaces, CashTieRule.ToEven, request.RoundingPolicy);
        var snapshot = data.Snapshot(frame);
        var market = data.Model.Build(snapshot, []);
        var cashContext = new SideValuationContext(market, new ExplicitDiscounting(ExactDecimal.Parse("1"), DiscountFactorSource.Undiscounted));
        var sources = plan.Prices.Where(price => price.ContractObservation is not null).Select(price => price.ContractObservation!).Distinct().ToImmutableArray();
        if (!sources.IsEmpty)
        {
            if (sources.Any(source => source.FixingAt > frame.At))
                throw Error("settlement_not_final", "Every contractual source observation must be due before determining cash.");
            if (snapshot.MarketCutoff != frame.At)
                throw Error("contract_observation_context", "This source consumer requires an explicit market cutoff equal to the valuation instant.");
            var context = (await new KnowledgeResolver(manifest.CatalogId).Read(connection, frame.ContextId ??
                throw Error("settlement_context", "Supply the exact certified context."), ct)).Context;
            var exact = PinnedContext.Exact(context);
            var samples = await ContractObservationSamples.Read(connection, database, data, frame, exact, sources, ct);
            var calculationContext = new ResolvedCalculationContext(exact.ContextId!.Value,
                SettlementHash(new { snapshot.Id, snapshot.Definitions, sources, context = exact }), frame.At,
                SchedulePreview.ParseAt(exact.KnownAt), frame.At, snapshot.MarketCutoff);
            var pricing = ContractObservationPricing.Compile(samples, calculationContext,
                new CustomCurves.PreparedBindings(sources.Select(source => source.Market.Curve).ToHashSet(), calculationContext));
            cashContext = cashContext.WithContractObservations(pricing, ConnectedScenario.Base(pricing.Plan, database.Calculations, ct));
        }
        var calculation = SwapSettlement.Calculate(resolved.Instrument, request.MembershipOrdinal, request.PaymentOrdinal,
            resolved.Quantity, key, cashContext, rounding);
        var contractHash = SettlementHash(new { cashContract = calculation.ContractHash, completion, policy = SwapPeriodCompletion.Policy });
        if (existing.ValueKind != JsonValueKind.Undefined && existing.Text("contract_hash") != contractHash)
            throw Error("settlement_continuity", "Changed determined payment terms require an explicit qualified continuity mapping.");
        var inputHash = calculation.InputHash;
        var previous = existing.ValueKind == JsonValueKind.Undefined ? default : state.GetProperty("determinations").EnumerateArray()
            .Where(d => d.Id("occurrence_id") == existing.Id("id")).OrderBy(d => d.GetProperty("ordinal").GetInt32()).LastOrDefault();
        var previousId = previous.ValueKind == JsonValueKind.Undefined ? (Guid?)null : previous.Id("id");
        var previousTotal = previousId is null ? new Money(default, calculation.Amount.Currency) : ExactMoney.Parse(previous.Text("rounded_total"), calculation.Amount.Currency).ToMoney();
        var contribution = CashRestatement.Contribution(calculation.Amount, previousId is null ? null : previousTotal);
        return new(calculation, state, frame.ContextId ?? throw Error("settlement_context", "Retain the certified calculation context."),
            contractHash, inputHash, SettlementHash(new
            {
                contractHash,
                inputHash,
                frame.Id,
                frame.At,
                calculation.Snapshot.Definitions,
                calculation.Occurrence,
                request.ExpectedRevision,
                previousId,
                settlementVersion = state.GetProperty("version").GetInt32()
            }), completion,
            terms.Discounting ?? throw Error("settlement_policy", "Retain the explicit swap discount policy."), previousId, previousTotal, contribution,
            previousId is null || previous.Text("input_hash") != inputHash);
    }

    public async Task<JsonElement> SettlementState(NpgsqlConnection connection, Guid trade, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT settlement_data.swap_state($1,$2)::text", manifest.CatalogId, trade);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }

    // An amendment dated before the trade's latest settlement activity needs its own permission (D442); the owned write decides.
    // This states the refusal such an amendment meets, or none.
    private async Task<string?> SettlementOrderRefusal(NpgsqlConnection connection, Guid trade, DateTimeOffset at, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT settlement_data.swap_activity_through($1,$2)", manifest.CatalogId, trade);
        if (await command.ExecuteScalarAsync(ct) is not DateTime activity) return null;
        var latest = new DateTimeOffset(DateTime.SpecifyKind(activity, DateTimeKind.Utc));
        return latest > at && !await PreviewDatabase.HasPermission(connection, "AmendBehindSettlement", ct) ?
            $"This swap has settlement activity at {latest.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC, after the working As of. Amend it at an As of at or after that time; an earlier one needs the Amend behind settlement permission." : null;
    }
    private async Task RequireSettlementOrder(NpgsqlConnection connection, Guid trade, DateTimeOffset at, CancellationToken ct)
    {
        if (await SettlementOrderRefusal(connection, trade, at, ct) is { } refusal) throw Error("swap_amendment_backdated", refusal);
    }

    public Task<object> DetermineSettlement(NpgsqlConnection connection, InputFrame frame, SwapSettlementDetermineRequest request, CancellationToken ct)
        => throw LifecycleRequired();
    internal async Task<object> DetermineSettlement(NpgsqlConnection connection, InputFrame frame, SwapSettlementDetermineRequest request, ScheduleContext source, SwapLifecycleInvocation invocation, CancellationToken ct)
    {
        if (request.Preview is not { Context.KnowledgeMode: "current", Context.ContextId: null } preview || request.OperationId == Guid.Empty ||
            request.DuePolicy != "swap_due_nominal_v1" || request.RecognitionPolicy != "swap_completed_period_trading_pnl_v1" ||
            request.CorrectionPolicy != "swap_explicit_correction_due_v1" || string.IsNullOrWhiteSpace(request.PreviewHash))
            throw Error("settlement_policy", "Explicitly enroll this swap under the supported due, per-period recognition, correction and currency-rounding policies.");
        var payload = JsonSerializer.Serialize(request, RiskJobs.Json);
        if (await SettlementCommandReplay.Read(connection, manifest.CatalogId, request.OperationId, payload, ct) is { } prior) return prior;
        var prepared = await WithSettlementSource(connection, frame, source, (data, pinned) => PrepareSettlement(connection, data, pinned, preview, ct), ct);
        if (request.PreviewHash != prepared.PreviewHash) throw Error("settlement_stale_preview", "Final inputs or contractual terms changed; recalculate and review settlement.");
        var value = prepared.Calculation;
        var correctionDue = request.CorrectionDueAt is { } submittedDue ? SettlementInstant(submittedDue, "settlement_correction_due") : (DateTimeOffset?)null;
        var due = correctionDue ?? value.Evidence.Plan.PaymentAt;
        if (due > frame.At && (due.Year is < 1901 or > 2199 || prepared.Discounting && DateOnly.FromDateTime(due.UtcDateTime) == DateOnly.FromDateTime(frame.At.UtcDateTime)))
            throw Error("settlement_discount_instant", "The selected future-cash discount policy supports UTC dates in 1901–2199; discounted intraday future cash requires a separately supported convention.");
        var calculation = JsonSerializer.Serialize(new
        {
            contextId = prepared.ContextId,
            contractualDue = LifecycleNative.Instant(value.Evidence.Plan.PaymentAt),
            completionAt = LifecycleNative.Instant(prepared.Completion.At),
            completionPolicy = SwapPeriodCompletion.Policy,
            contractHash = prepared.ContractHash,
            inputHash = prepared.InputHash,
            total = value.Amount.Amount.ToString(),
            numerator = value.ExactAmount.Numerator,
            denominator = value.ExactAmount.Denominator,
            evidence = SettlementValue(value, prepared.Completion)
        }, RiskJobs.Json);
        await using var command = ScheduleStore.Command(connection, "SELECT lifecycle.determine_swap_action($1,$2::jsonb,$3,$4::jsonb)::text", manifest.CatalogId,
            invocation.Body.GetRawText(), invocation.AuthorityUntil, calculation);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }

    public Task<object> RecordSwapCash(NpgsqlConnection connection, InputFrame frame, SwapCashRequest request, CancellationToken ct)
        => throw LifecycleRequired();
    internal async Task<object> RecordSwapCash(NpgsqlConnection connection, InputFrame frame, SwapCashRequest request, ScheduleContext source, SwapLifecycleInvocation invocation, CancellationToken ct)
    {
        if (request.Context is not { KnowledgeMode: "current", ContextId: null, Convention: Convention } || request.OperationId == Guid.Empty ||
            request.TradeId == Guid.Empty || request.DeterminationId == Guid.Empty || string.IsNullOrWhiteSpace(request.Reference))
            throw Error("settlement_cash_input", "Supply an explicit current context, trade, contribution, cash amount, currency, effective instant and reference.");
        _ = ExactDecimal.Parse(Required(request.Amount));
        _ = SettlementInstant(request.EffectiveAt, "settlement_cash_input");
        var payload = JsonSerializer.Serialize(request, RiskJobs.Json);
        if (await SettlementCommandReplay.Read(connection, manifest.CatalogId, request.OperationId, payload, ct) is { } prior) return prior;
        var context = await WithSettlementSource(connection, frame, source, async (data, pinned) =>
        {
            _ = await SettlementState(connection, request.TradeId, ct);
            return pinned.ContextId ?? throw Error("settlement_context", "Retain the recording context.");
        }, ct);
        if (context != source.ContextId) throw Error("lifecycle_context", "Retain the exact reviewed cash source context.");
        await using var command = ScheduleStore.Command(connection, "SELECT lifecycle.record_swap_payment_action($1,$2::jsonb,$3)::text", manifest.CatalogId,
            invocation.Body.GetRawText(), invocation.AuthorityUntil);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }
    internal static MarketDataException LifecycleRequired() => new("lifecycle_configuration_required", "Configure and review the exact swap lifecycle action before recording settlement or cash.");

    // Lifecycle review pins its source context explicitly. The owned write stays
    // current-authorized after restoring the read scope; native expected-head
    // guards still decide whether those selected facts can be accepted.
    private async Task<T> WithSettlementSource<T>(NpgsqlConnection connection, InputFrame frame, ScheduleContext source,
        Func<PreviewData, InputFrame, Task<T>> read, CancellationToken ct)
    {
        var view = TradingView.Reread(frame, source);
        await using (var save = ScheduleStore.Command(connection, "SAVEPOINT swap_lifecycle_source")) await save.ExecuteNonQueryAsync(ct);
        try { return (T)await new TradeReads(database).Read(connection, view, async data => (object)(await read(data, view.CalculationFrame))!, ct); }
        finally
        {
            await using var restore = ScheduleStore.Command(connection, "ROLLBACK TO SAVEPOINT swap_lifecycle_source; RELEASE SAVEPOINT swap_lifecycle_source");
            await restore.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }

    private static bool TradingInstantSupported(DateTimeOffset value) => value.Offset == TimeSpan.Zero && value.Ticks % 10 == 0 && value != default && value.Year < 9999;
    private static DateTimeOffset SettlementInstant(string? value, string code)
    {
        try
        {
            var at = SchedulePreview.ParseAt(value);
            if (!TradingInstantSupported(at)) throw Error(code, "Unsupported settlement instant.");
            return at;
        }
        catch (MarketDataException) { throw Error(code, "Supply an explicit UTC instant at microsecond precision for the cash or correction due date."); }
    }

    private static ImmutableArray<SwapPeriodCompletion> SettlementCompletions(SidedInstrument instrument)
    {
        return instrument.Sides.SelectMany((membership, slot) => membership.Side switch
        {
            FixedSide fixedSide => fixedSide.Periods.Select(p => new SwapPeriodCompletion(slot, p.DeliveryFrom, p.DeliveryTo,
                p.DeliveryCompletionAt ?? PaymentDatePolicy.Start(p.DeliveryTo), fixedSide.PowerQuantity is null ? "date_only_utc_v1" : "retained_contract_clock_v1")),
            FloatingSide floating => floating.Periods.Select(p => new SwapPeriodCompletion(slot, p.DeliveryFrom, p.DeliveryTo,
                p.DeliveryCompletionAt ?? PaymentDatePolicy.Start(p.DeliveryTo), floating.PowerQuantity is null ? "date_only_utc_v1" : "retained_contract_clock_v1")),
            _ => throw Error("settlement_completion", "Select the retained dated financial Side completion contract.")
        }).ToImmutableArray();
    }

    private static SwapSettlementInputs SettlementInputs(JsonElement row, Quantity quantity, ReferenceKey currency, JsonElement state, ImmutableArray<SwapPeriodCompletion> completions)
    {
        var zero = ExactMoney.Parse("0", currency);
        var occurrences = state.GetProperty("occurrences").EnumerateArray().ToDictionary(o => o.Id("id"));
        var determinations = state.GetProperty("determinations").EnumerateArray().ToArray();
        var payments = state.GetProperty("payments").EnumerateArray().ToArray();
        var contributions = determinations.Select(d =>
        {
            var o = occurrences[d.Id("occurrence_id")];
            if (o.Text("due_policy") != "swap_due_nominal_v1" || o.Text("recognition_policy") != "swap_completed_period_trading_pnl_v1")
                throw Error("settlement_policy", "The retained lifecycle policy is unsupported.");
            var applied = state.GetProperty("allocations").EnumerateArray().Where(p => p.Id("determination_id") == d.Id("id"))
                .Select(p => ExactMoney.Parse(p.Text("amount"), currency)).Aggregate(zero, (a, b) => a.Add(b));
            return new SettlementContribution(d.Id("id"), o.GetProperty("membership_ordinal").GetInt32(), Date(o.Text("delivery_from")), Date(o.Text("delivery_to")),
                d.GetProperty("ordinal").GetInt32(), d.Instant("due_at"), ExactMoney.Parse(d.Text("contribution"), currency), applied);
        }).ToImmutableArray();
        var rounding = determinations.GroupBy(d => d.Id("occurrence_id")).Select(g => g.MaxBy(d => d.GetProperty("ordinal").GetInt32()))
            .Select(d => ExactMoney.Parse(d.Text("rounded_total"), currency).Subtract(ExactMoney.Parse(d.Text("exact_numerator") + "/" + d.Text("exact_denominator"), currency)))
            .Aggregate(zero, (a, b) => a.Add(b));
        return new(row.Id("trade_id"), row.Id("binding_id"), quantity, contributions,
            payments.Select(p => ExactMoney.Parse(p.Text("amount"), currency)).Aggregate(zero, (a, b) => a.Add(b)), rounding,
            completions,
            "swap_due_nominal_v1", "swap_completed_period_trading_pnl_v1");
    }

    private sealed record LifecycleEvaluation(SidedInstrument Instrument, Quantity Quantity, SwapSettlementInputs Inputs,
        SwapLifecycleValue Value, JsonElement State);
    private async Task<LifecycleEvaluation> EvaluateLifecycle(NpgsqlConnection connection, PreviewData data, InputFrame frame, JsonElement row,
        SwapWriteRequest terms, JsonElement state, CancellationToken ct, RetainedScheduleStore? schedules = null, ContractObservationSamples.History? sourceHistories = null, CustomCurves.PreparationScope? preparationScope = null)
        => (await PrepareLifecycle(connection, data, frame, row, terms, state, ct, schedules, sourceHistories, preparationScope)).Calculate(ct);
    private sealed record PreparedLifecycle(SidedInstrument Instrument, MarketSnapshot Snapshot, Func<CancellationToken, LifecycleEvaluation> Calculate);
    private async Task<PreparedLifecycle> PrepareLifecycle(NpgsqlConnection connection, PreviewData data, InputFrame frame, JsonElement row,
        SwapWriteRequest terms, JsonElement state, CancellationToken ct, RetainedScheduleStore? schedules = null, ContractObservationSamples.History? sourceHistories = null, CustomCurves.PreparationScope? preparationScope = null)
    {
        (data, frame) = await ScheduledMarket(connection, data, frame, terms.DefinitionRevisionId, ct);
        var resolved = await ResolveRetained(connection, data, frame, terms, row.Id("instrument_id"), row.Id("fixed_side_id"), row.Id("floating_side_id"), ct, schedules);
        return await PrepareLifecycle(connection, data, frame, row, terms, resolved.Instrument, resolved.Quantity, state, ct, sourceHistories, preparationScope);
    }
    // The settlement facts belong to the trade by membership and delivery month, so they value any instrument of the trade
    // whose started months are unchanged: its retained head, or the terms an amendment proposes.
    private async Task<(LifecycleEvaluation Evaluation, MarketSnapshot Snapshot)> EvaluateLifecycle(NpgsqlConnection connection, PreviewData data, InputFrame frame, JsonElement row,
        SwapWriteRequest terms, SidedInstrument instrument, Quantity quantity, JsonElement state, CancellationToken ct, ContractObservationSamples.History? sourceHistories = null, CustomCurves.PreparationScope? preparationScope = null)
    {
        var prepared = await PrepareLifecycle(connection, data, frame, row, terms, instrument, quantity, state, ct, sourceHistories, preparationScope);
        return (prepared.Calculate(ct), prepared.Snapshot);
    }
    private async Task<PreparedLifecycle> PrepareLifecycle(NpgsqlConnection connection, PreviewData data, InputFrame frame, JsonElement row,
        SwapWriteRequest terms, SidedInstrument instrument, Quantity quantity, JsonElement state, CancellationToken ct, ContractObservationSamples.History? sourceHistories = null, CustomCurves.PreparationScope? preparationScope = null)
    {
        var inputs = SettlementInputs(row, quantity, instrument.Currency, state, SettlementCompletions(instrument));
        var snapshot = data.Snapshot(frame);
        var enabled = terms.Discounting ?? throw Error("settlement_policy", "Select the explicit swap discount policy.");
        var mapping = enabled ? await Discount(connection, data, frame, instrument.Currency, ct) : null;
        // Resolve discount coverage during preparation; this provider belongs only
        // to this binding's one calculation.
        var discounting = new CurrencyDefaultDiscounting(inputs.DiscountKeys(instrument, snapshot), snapshot, enabled, mapping);
        var context = (await new KnowledgeResolver(manifest.CatalogId).Read(connection, frame.ContextId ?? throw Error("settlement_context", "Supply the exact certified context."), ct)).Context;
        var connected = await CustomCurves.PrepareMarket(connection, database, data, frame, snapshot, context, [instrument], instrument.DependenciesAt(snapshot), CustomCurves.MarketPreparation.ValuationDependencies, ct,
            activePrices: inputs.RequiredPrices(instrument), sourceHistories: sourceHistories, preparationScope: preparationScope);
        return new(instrument, snapshot, cancellation => new(instrument, quantity, inputs, inputs.Evaluate(instrument,
            connected.Valuation.PaymentContext(connected.Bindings, connected.Authority, discounting, cancellation)), state));
    }
    private async Task<(SwapLifecycleValue Value, ScheduledResolution Resolved, MarketSnapshot Snapshot)> ProposedLifecycle(NpgsqlConnection connection, PreviewData data, InputFrame frame,
        JsonElement head, SwapWriteRequest proposed, JsonElement state, CancellationToken ct)
    {
        (data, frame) = await ScheduledMarket(connection, data, frame, proposed.DefinitionRevisionId, ct);
        data = await SideCalendarPolicies.Prepare(connection, data, SideCalendarPolicies.Inputs(proposed), ct);
        var resolved = ResolveScheduled(data, proposed);
        var result = await EvaluateLifecycle(connection, data, frame, head, proposed, resolved.Instrument, resolved.Quantity, state, ct);
        return (result.Evaluation.Value, resolved, result.Snapshot);
    }

    public async Task<object> InspectSettlement(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapSettlementReadRequest request, CancellationToken ct)
    {
        if (request.DuePolicy != "swap_due_nominal_v1" || request.RecognitionPolicy != "swap_completed_period_trading_pnl_v1")
            throw Error("settlement_policy", "Explicitly select the supported due-cash and completed-period trading P&L policies.");
        var rows = await Rows(connection, request.TradeId, ct);
        var row = request.Revision is { } revision ? One(rows.Where(r => int.Parse(r.Text("revision"), CultureInfo.InvariantCulture) == revision)) : rows.LastOrDefault();
        if (row.ValueKind == JsonValueKind.Undefined) throw Error("swap_trade", "The selected trade is unavailable.");
        (data, frame) = await ScheduledMarket(connection, data, frame, row.Id("definition_revision_id"), ct);
        var state = await SettlementState(connection, request.TradeId, ct);
        if (request.Revision is { } selected && selected != int.Parse(rows[^1].Text("revision"), CultureInfo.InvariantCulture) && state.GetProperty("version").GetInt32() != 0)
            throw Error("settlement_revision", "Select the trade revision effective in this certified context; retained settlement does not attach to superseded economics.");
        var result = await EvaluateLifecycle(connection, data, frame, row, Terms(data, row, frame.Id), state, ct);
        return new
        {
            state = State(data, row, frame.Id),
            settlement = state,
            valuation = LifecycleValue(result.Value),
            currency = result.Instrument.Currency,
            currencyLabel = One(data.References["currencies"].Where(c => c.Text("code") == result.Instrument.Currency.Code)).Text("display_code"),
            balances = result.Inputs.Contributions.Select(c => new
            {
                determinationId = c.Id,
                c.MembershipOrdinal,
                deliveryFrom = Date(c.DeliveryFrom),
                deliveryTo = Date(c.DeliveryTo),
                c.Ordinal,
                c.DueAt,
                amount = Exact(c.Amount),
                applied = Exact(c.Applied),
                outstanding = Exact(c.Outstanding)
            }),
            cashMovements = state.GetProperty("payments").EnumerateArray().Select(p => new
            {
                id = p.Id("id"),
                determinationId = p.OptionalId("determination_id"),
                recordKind = p.Text("record_kind"),
                allocations = state.GetProperty("allocations").EnumerateArray().Where(a => a.Id("payment_id") == p.Id("id")).Select(a => new { determinationId = a.Id("determination_id"), amount = a.Text("amount") }),
                amount = p.Text("amount"),
                reversalAmount = Exact(ExactMoney.Parse(p.Text("amount"), result.Instrument.Currency).Scale(ExactDecimal.Parse("-1"))),
                effectiveAt = p.Text("cash_at"),
                reference = p.Text("reference"),
                groupSettlementId = p.OptionalId("group_settlement_id"),
                canReverse = p.OptionalId("group_settlement_id") is null && p.GetProperty("reverses_id").ValueKind == JsonValueKind.Null &&
                    !state.GetProperty("payments").EnumerateArray().Any(other => other.OptionalId("reverses_id") == p.Id("id"))
            }),
            decimalPlaces = int.Parse(One(data.References["currencies"].Where(c => c.Text("code") == result.Instrument.Currency.Code)).Text("display_minor_units"), CultureInfo.InvariantCulture),
            roundingPolicy = SwapSettlementRounding.Implementation,
            completionPolicy = SwapPeriodCompletion.Policy,
            request.DuePolicy,
            request.RecognitionPolicy
        };
    }

    private static object LifecycleValue(SwapLifecycleValue value) => new
    {
        remainingValue = Exact(value.RemainingValue),
        determinedOutstanding = Exact(value.DeterminedOutstanding),
        determinedPv = Exact(value.DeterminedPv),
        dueBalance = Exact(value.DueBalance),
        realized = Exact(value.Realized),
        unrealized = Exact(value.Unrealized),
        netCash = Exact(value.NetCash),
        corrections = Exact(value.Corrections),
        roundingEffect = Exact(value.RoundingEffect),
        estimatedRemainingPv = Exact(value.EstimatedRemainingPv),
        payments = value.Payments.Select(p => new
        {
            p.MembershipOrdinal,
            p.Plan.Key.Ordinal,
            p.Plan.Key.SideId,
            deliveryFrom = Date(p.Plan.DeliveryFrom),
            deliveryTo = Date(p.Plan.DeliveryTo),
            p.Plan.PaymentAt,
            p.State,
            p.Final,
            p.Realized,
            p.CompletionAt,
            contractualAmount = Exact(p.ContractualAmount),
            remainingValue = Exact(p.RemainingValue)
        })
    };

    internal async Task<object> PnlRead(NpgsqlConnection connection, PreviewData data, InputFrame frame, SwapPnlRequest request, CancellationToken ct, SwapPnlSide? opening = null)
    {
        if (request.TradeIds.IsDefault || request.BookIds.IsDefault || request.TradeIds.Length > 256 || request.BookIds.Length > 64 || request.TradeIds.Distinct().Count() != request.TradeIds.Length ||
            request.BookIds.Distinct().Count() != request.BookIds.Length || request.ContractChanges is not ("reject_contract_changes_v1" or SwapContractBridge.Policy) ||
            request.DuePolicy != "swap_due_nominal_v1" || request.RecognitionPolicy != "swap_completed_period_trading_pnl_v1")
            throw Error("settlement_bridge", "Select explicit financial-swap scopes, due/recognition policies and the unchanged-contract bridge.");
        var books = await BookScope.Read(connection, manifest.CatalogId, ct); BookScope.Validate(books, request.BookIds, []);
        // Select authoritative heads before hydration. The native latest-row
        // fence refuses a hidden required child instead of revealing an older
        // revision. Keep book membership until reconciliation can detect moves.
        var selected = request.TradeIds.IsEmpty ? null : request.TradeIds.ToImmutableHashSet();
        var heads = await Rows(connection, null, ct, latestBooks: [], trades: selected);
        var rows = heads.Where(r => request.BookIds.IsEmpty || request.BookIds.Contains(r.Id("book_id"))).ToArray();
        var allRows = request.ContractChanges == SwapContractBridge.Policy && rows.Length > 0 ?
            await Rows(connection, null, ct, trades: rows.Select(r => r.Id("trade_id")).ToImmutableHashSet()) : [];
        var results = ImmutableArray.CreateBuilder<SwapPnlHolding>();
        foreach (var row in rows)
        {
            var market = await ScheduledMarket(connection, data, frame, row.Id("definition_revision_id"), ct);
            var state = await SettlementState(connection, row.Id("trade_id"), ct);
            var value = await EvaluateLifecycle(connection, market.Data, market.Frame, row, Terms(market.Data, row, market.Frame.Id), state, ct);
            var token = SettlementHash(new
            {
                instrument = row.Id("instrument_id"),
                quantity = row.Text("quantity"),
                book = row.Id("book_id"),
                parties = TradeParties.State(manifest.CatalogId, row)
            });
            SwapLifecycleValue? prior = null;
            var first = opening?.Holdings.SingleOrDefault(h => h.TradeId == row.Id("trade_id"));
            if (request.ContractChanges == SwapContractBridge.Policy && first is not null && first.Row.Text("revision") != row.Text("revision"))
                await QualifyBridgeAmendments(connection, data, frame, first.Row, row, allRows, state, ct);
            if (request.ContractChanges == SwapContractBridge.Policy && opening is not null && first is null)
            {
                var original = allRows.Where(r => r.Id("trade_id") == row.Id("trade_id")).MinBy(r => r.Number("revision"));
                if (original.Text("revision") != "1") throw Error("settlement_contract_change", "New-trade history must include its original exact booking.");
                if (row.Text("revision") != "1") await QualifyBridgeAmendments(connection, data, frame, original, row, allRows, state, ct);
            }
            if (request.ContractChanges == SwapContractBridge.Policy && first is not null && first.ContractToken != token)
            {
                var visiblePrior = allRows.SingleOrDefault(r => r.Id("trade_id") == first.TradeId && r.Text("revision") == first.Row.Text("revision"));
                if (visiblePrior.ValueKind == JsonValueKind.Undefined) throw Error("settlement_contract_change", "Prior exact terms are unavailable under closing-context authority.");
                prior = await PriorTermsAtClosing(connection, data, frame, first with { Row = visiblePrior }, row, state, ct);
            }
            results.Add(new(row.Id("trade_id"), row.Id("book_id"), token, value.Value, state.GetProperty("payments").EnumerateArray()
                .Select(p => new SwapPnlCash(p.Instant("cash_at"), ExactMoney.Parse(p.Text("amount"), value.Instrument.Currency))).ToImmutableArray())
            { Row = row, PriorTermsAtClosing = prior });
        }
        return new SwapPnlSide(frame.At, results.ToImmutable()) { VisibleBooks = heads.ToImmutableDictionary(r => r.Id("trade_id"), r => r.Id("book_id")) };
    }

    internal static object ReconcilePnl(SwapPnlSide opening, SwapPnlSide closing, SwapPnlRequest request)
    {
        if (request.ContractChanges == SwapContractBridge.Policy) return ReconcileContractPnl(opening, closing, request);
        var old = opening.Holdings.ToDictionary(h => h.TradeId); var current = closing.Holdings.ToDictionary(h => h.TradeId);
        if (old.Count == 0 || !old.Keys.ToHashSet().SetEquals(current.Keys) ||
            !request.TradeIds.IsEmpty && !request.TradeIds.ToHashSet().SetEquals(current.Keys) || old.Any(p => p.Value.ContractToken != current[p.Key].ContractToken))
            throw Error("settlement_contract_change", "The complete selected swap scope must be unchanged. New trades and contractual changes require separately qualified bridge contributions.");
        var rows = old.OrderBy(p => p.Key).Select(p => new
        {
            opening = p.Value,
            closing = current[p.Key],
            bridge = SwapEconomicBridge.Calculate(p.Value.Value, current[p.Key].Value,
            current[p.Key].Cash.Where(c => c.At > opening.At && c.At <= closing.At).Select(c => c.Amount)
                .Aggregate(ExactMoney.Parse("0", p.Value.Value.NetCash.Currency), (a, b) => a.Add(b)))
        }).ToArray();
        object Bridge(SwapEconomicBridge b) => new
        {
            economicPnl = Exact(b.EconomicPnl),
            remainingValueMovement = Exact(b.RemainingValueMovement),
            netCashMovement = Exact(b.NetCashMovement),
            realizedTransfer = Exact(b.RealizedTransfer),
            unrealizedMovement = Exact(b.UnrealizedMovement),
            contractualCashMovement = Exact(b.ContractualCashMovement),
            discountEffectMovement = Exact(b.DiscountEffectMovement),
            correctionsMovement = Exact(b.CorrectionsMovement),
            roundingEffectMovement = Exact(b.RoundingEffectMovement),
            periodCashReceived = Exact(b.PeriodCashReceived),
            priorCashKnowledgeAdjustment = Exact(b.PriorCashKnowledgeAdjustment)
        };
        return new
        {
            implementation = "unchanged_swap_economic_bridge_v1",
            scope = "financial_swaps",
            request.TradeIds,
            request.BookIds,
            overlaps = "Economic P&L equals remaining-value movement plus period cash and any separately shown prior-cash knowledge adjustment, and also realized transfer plus unrealized movement. Contractual cash movement plus discount-effect movement is another reconciliation. Contractual cash movement includes forecast/final fixing transitions; discount effect includes changing balances. Corrections and rounding are overlapping detail, not additional earnings.",
            trades = rows.Select(r => new
            {
                r.opening.TradeId,
                r.opening.BookId,
                currency = r.bridge.EconomicPnl.Currency,
                opening = LifecycleValue(r.opening.Value),
                closing = LifecycleValue(r.closing.Value),
                bridge = Bridge(r.bridge),
                transitions = r.closing.Value.Payments.Select(p =>
                {
                    var first = r.opening.Value.Payments.Single(o => o.MembershipOrdinal == p.MembershipOrdinal && o.Plan.DeliveryFrom == p.Plan.DeliveryFrom && o.Plan.DeliveryTo == p.Plan.DeliveryTo);
                    return new
                    {
                        p.MembershipOrdinal,
                        deliveryFrom = Date(p.Plan.DeliveryFrom),
                        deliveryTo = Date(p.Plan.DeliveryTo),
                        openingState = first.State,
                        closingState = p.State,
                        forecastToFinal = !first.Final && p.Final,
                        openingPv = Exact(first.RemainingValue),
                        closingPv = Exact(p.RemainingValue)
                    };
                })
            }),
            totals = rows.GroupBy(r => (r.opening.BookId, r.bridge.EconomicPnl.Currency)).Select(g => new
            {
                g.Key.BookId,
                g.Key.Currency,
                economicPnl = Exact(g.Select(r => r.bridge.EconomicPnl).Aggregate((a, b) => a.Add(b))),
                realizedTransfer = Exact(g.Select(r => r.bridge.RealizedTransfer).Aggregate((a, b) => a.Add(b))),
                unrealizedMovement = Exact(g.Select(r => r.bridge.UnrealizedMovement).Aggregate((a, b) => a.Add(b))),
                netCashMovement = Exact(g.Select(r => r.bridge.NetCashMovement).Aggregate((a, b) => a.Add(b))),
                periodCashReceived = Exact(g.Select(r => r.bridge.PeriodCashReceived).Aggregate((a, b) => a.Add(b))),
                priorCashKnowledgeAdjustment = Exact(g.Select(r => r.bridge.PriorCashKnowledgeAdjustment).Aggregate((a, b) => a.Add(b)))
            })
        };
    }

    private static object SettlementValue(SwapPaymentCalculation value, SwapPeriodCompletion completion) => new
    {
        completion,
        completionPolicy = SwapPeriodCompletion.Policy,
        value.Occurrence,
        value.InstrumentId,
        sidePayment = value.Evidence.Plan.Key,
        paymentAt = value.Evidence.Plan.PaymentAt,
        implementation = SwapPaymentCalculation.Implementation,
        value.NumericalPolicy,
        evidenceIdentityVersion = SwapPaymentCalculation.EvidenceIdentityVersion,
        value.ContractHash,
        value.InputHash,
        value.Rounding,
        exactAmount = Exact(value.ExactAmount),
        amount = value.Amount.Amount.ToString(),
        roundingEffect = Exact(value.RoundingEffect),
        value.Amount.Currency,
        bookedQuantity = value.BookedQuantity.Amount.ToString(),
        resolvedQuantity = value.ResolvedQuantity.ToExactString(),
        coefficient = value.Coefficient.ToString(),
        quantityRatio = new
        {
            numerator = value.QuantityRatio.Numerator.ToString(CultureInfo.InvariantCulture),
            denominator = value.QuantityRatio.Denominator.ToString(CultureInfo.InvariantCulture)
        },
        snapshotId = value.Snapshot.Id,
        value.Snapshot.Definitions,
        asOf = value.Snapshot.ValuationAt,
        value.Snapshot.MarketCutoff,
        prices = value.Evidence.Prices.Select(p => new
        {
            price = ExactPrice(p.ExactPrice),
            p.ExactPrice.Unit,
            p.State,
            p.Term.Lookup,
            p.Term.ContractObservation,
            p.Term.Spread,
            weight = p.Term.Weight.ToString(),
            lineage = p.Lineage.OrderBy(k => k.Id).ToImmutableArray()
        }),
        applications = value.Evidence.Applications.Select(a => new
        {
            a.Application.TargetFrom,
            a.Application.TargetTo,
            a.Application.PriceOrdinal,
            a.Application.MappingRule,
            weight = a.Application.Weight.ToString(),
            unitCash = Exact(a.CashContribution)
        })
    };
}
