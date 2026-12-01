using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TicketAmendRequest([property: JsonRequired] FuturesReadRequest Context, [property: JsonRequired] TicketDraft Draft,
 [property: JsonRequired] Guid TradeId, [property: JsonRequired] Guid BindingId, [property: JsonRequired] int ExpectedRevision, [property: JsonRequired] Guid DefinitionRevisionId,
 [property: JsonRequired] string Reason, [property: JsonRequired] string Policy, Guid? OperationId = null, string? EffectiveDay = null, TicketSwingSplit? SwingSplit = null);

// The limits each binding states for its own days of the swing period an effective day cuts (D503), as the person entered
// them: the kept binding's from the period's first day, and the successor's for its first period. Shared chooses instead to
// keep the right's own limits for that period as one budget across the bindings (D508).
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TicketSwingSplit([property: JsonRequired] string PeriodFrom, TicketSwingShare? Kept, TicketSwingShare? Successor, bool? Shared = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TicketSwingShare(string? TotalMinimum, string? TotalMaximum, string? ChangeCount);

// Two explicit amendment profiles. One replaces an unstarted composition, retaining the original booking and every
// earlier owned physical occurrence. The other gives a running trade new terms from an effective gas day forward:
// its earlier instruments keep the days before it, and everything recorded against them.
internal static class GasAmendments
{
    internal const string Policy = "future_gas_composition_replace_v1";
    internal const string RunningPolicy = "running_gas_composition_forward_v1";
    internal static string? Message(string code) => code switch
    {
        "gas_revision_conflict" => "The trade changed or is outside this working date. Open its latest revision before amending.",
        "gas_amendment_denied" => "Your current role does not have Amend Trade permission.",
        "gas_amendment_legacy" => "Legacy single-point gas trades do not support amendments yet.",
        "gas_amendment_started" => "Gas amendments currently require all original and replacement delivery and charge days to be in the future.",
        "gas_amendment_swing" => "A commercial election has been recorded against this binding.",
        "gas_amendment_payment" => "A payment is recorded on an original charge. The trade must retain its current binding.",
        "gas_amendment_payment_period" => "A recorded payment settles gas days on both sides of the effective day. Revise its allocation, choose a later effective day, or amend with the Amend behind settlement permission; the payment then settles only the days its terms keep.",
        "gas_amendment_paid" => "A recorded payment settles only gas days on or after the effective day, which these terms would no longer hold. Revise the payment before amending from that day.",
        "gas_amendment_operational" => "This gas trade has operational quantities, service agreements or facility references. Amendment continuity is not supported yet.",
        "gas_amendment_limit" => "This gas trade has reached the supported revision limit.",
        "gas_amendment_binding" => "Retain the selected trade's exact gas definition revision.",
        "gas_amendment_input" => "Select the gas amendment policy, exact trade revision and a reason of 1–500 characters.",
        "gas_amendment_effective" => "Name an effective gas day that has not started, is the first day of the new terms and follows a retained day without a gap.",
        "gas_amendment_term" => "The new terms drop or end early a physical side that is still running. Ending earlier is a termination, not an amendment.",
        "gas_amendment_party" => "An amendment of a running trade keeps its book, legal entity and counterparty.",
        "gas_amendment_retained" => "Earlier terms of this trade are kept for the gas days before an effective day. A whole replacement would drop them; only an amendment from an effective gas day forward can change it.",
        "gas_amendment_recorded" => "A quantity is recorded for a gas day on or after the effective day.",
        "gas_amendment_operations" => "A delivery request, balance statement or imbalance agreement is recorded for a gas day on or after the effective day. Choose a later effective day.",
        "gas_amendment_service_pool" => "A pipeline account of this trade has active terms into the effective day, and the new terms do not state its side in the same pipeline, zone, point, product and unit. End or deactivate its terms before the effective day, or keep the side in its pool.",
        "gas_amendment_planned" => "A current facility or route plan allocates this trade a gas day on or after the effective day. Withdraw that allocation first, then plan the day on the new terms once the amendment is made.",
        "gas_amendment_rights" => "An exercise period holds gas days on both sides of the effective day. Choose an effective day that starts such a period.",
        "gas_amendment_swing_split" => "The effective day cuts a daily quantity period limited by a per-period total or a changed-day count. State each binding's own limits for its days of that period, exactly the totals and count the right limits it with.",
        "gas_amendment_swing_budget" => "The effective day cuts a daily quantity period limited by a per-period total or a changed-day count. Choose exactly one way to hold it: each binding's own stated limits for its days, or one budget of the right's own limits shared by the bindings. A period already shared stays shared.",
        "gas_amendment_swing_shared" => "One budget is shared only by a period the right's own limits still govern, and only when the new terms restate the cut swing right unchanged, on the same physical terms of its swing source and held daily quantity, on every remaining gas day of that period and no other day of its month, with no exercise right on either binding. Otherwise state each binding's limits.",
        "gas_amendment_swing_extension" => Extension(null),
        "gas_amendment_swing_feasibility" => "The elections recorded for the gas days these terms keep leave no feasible completion within the limits stated for those days.",
        "gas_amendment_elected" => "An election is recorded for a gas day or exercise period on or after the effective day. Withdraw it with the withdrawal in force by the amendment's time, or choose a later effective day.",
        "gas_amendment_cashout_basis" => "A pipeline account's imbalance cash-out continues across the effective day. State the cash-out on that physical side again with the same statement basis, daily imbalance or month-to-date balance.",
        "gas_amendment_charge" => "The effective day falls inside a row of a retained charge. Choose the first gas day of a calendar month for a capacity charge, so the charge is cut between its rows.",
        "gas_amendment_charge_clock" => "A retained charge runs past the effective day, but the physical side whose gas day it uses ends before that day, so the new terms cannot state the charge again. Choose an effective day on or before that side's last gas day.",
        "gas_amendment_charge_terms" => "A retained charge runs past the effective day. State it again from that day with the same terms to the same end; dropping or changing it from a cut is not supported.",
        "gas_amendment_billed" => "A cash determination is recorded for a gas day on or after the effective day.",
        "gas_amendment_ended" => "Every gas day this trade could take new terms from has started. Nothing remains to amend.",
        "gas_amendment_kept" => "This binding keeps earlier terms for the gas days before a later effective day. Amend the trade from its latest terms.",
        _ => null
    };
    // A whole-term limit in question runs on from the effective day, whether this amendment cuts it or an earlier one did.
    // The refusal names the term's last gas day where the split read gives it.
    static string Extension(string? through)
    {
        var day = through ?? "that term's last gas day";
        return $"A daily quantity limit over a whole term, which the effective day divides whether this amendment or an earlier one cuts it, ends on {day}. " +
         $"The new terms run the right's swing source past that day, and stating a share of a longer term is not supported yet: end the new terms' swing source by {day}.";
    }
    static string SplitRefusal(JsonElement refusal) => refusal.Text("code") == "gas_amendment_swing_extension" && refusal.OptionalText("through") is { } through
     ? Extension(through) : Message(refusal.Text("code"))!;

    static async Task<string?> Refusal(NpgsqlConnection c, Guid catalog, Guid trade, Guid binding, int revision, DateTimeOffset at, CancellationToken ct, DateOnly? effective = null)
    {
        await using var q = effective is { } day ?
         ScheduleStore.Command(c, "SELECT security.gas_running_amendment_refusal($1,$2,$3,$4,$5,$6)", catalog, trade, revision, binding, at, day) :
         ScheduleStore.Command(c, "SELECT security.gas_amendment_refusal($1,$2,$3,$4,$5)", catalog, trade, revision, binding, at);
        return await q.ExecuteScalarAsync(ct) as string;
    }
    // Asked without a day, the running refusal answers every refusal that does not depend on one, then asks for the day.
    static async Task<string?> RunningRefusal(NpgsqlConnection c, Guid catalog, Guid trade, Guid binding, int revision, DateTimeOffset at, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT security.gas_running_amendment_refusal($1,$2,$3,$4,$5,NULL)", catalog, trade, revision, binding, at);
        return await q.ExecuteScalarAsync(ct) as string;
    }
    // The whole replacement while nothing has started and nothing is recorded; otherwise the amendment from a day the
    // ticket states, when some day could take it. Refusals that depend on that day are given when it is stated.
    internal static async Task<GasTicketAvailability> Action(NpgsqlConnection c, Guid catalog, Guid trade, Guid binding, int revision, DateTimeOffset at, bool working, CancellationToken ct)
    {
        if (!working) return new(false, "Return to working data to amend this trade.");
        var code = await Refusal(c, catalog, trade, binding, revision, at, ct);
        if (code is null) return new(true, null, Policy);
        // The forward amendment keeps every day before its effective day, with the quantities and elections recorded for them.
        if (code is "gas_amendment_started" or "gas_amendment_retained" or "gas_amendment_operational" or "gas_amendment_swing" or "gas_revision_conflict")
        {
            var running = await RunningRefusal(c, catalog, trade, binding, revision, at, ct);
            if (running == "gas_amendment_effective") return new(true, null, RunningPolicy);
            code = running == "gas_revision_conflict" && await Kept(c, catalog, trade, binding, revision, ct) ? "gas_amendment_kept" : running ?? code;
        }
        return new(false, Message(code) ?? throw new MarketDataException("gas_amendment_input", "The gas amendment eligibility response is unsupported."));
    }
    // A binding of the latest revision that is not its own instrument governs earlier days only.
    static async Task<bool> Kept(NpgsqlConnection c, Guid catalog, Guid trade, Guid binding, int revision, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT EXISTS(SELECT 1 FROM trading.gas_revision_bindings b JOIN trading.gas_trade_revisions h USING(catalog_id,trade_id,revision) " +
         "WHERE(b.catalog_id,b.trade_id,b.revision,b.instrument_id)=($1,$2,$3,$4) AND h.instrument_id<>b.instrument_id " +
         "AND h.revision=(SELECT max(r.revision) FROM trading.gas_trade_revisions r WHERE(r.catalog_id,r.trade_id)=($1,$2)))", catalog, trade, revision, binding);
        return await q.ExecuteScalarAsync(ct) is true;
    }
    // A swing period's stated limits (D503) and a shared budget (D508) belong to a running amendment that cuts it: a new
    // trade's booking or preview and a whole replacement refuse them.
    internal static void RequireNoSwingStatement(GasCompositionRequest body)
    {
        if (body.KeptSwingPeriod is not null || body.SharedSwingPeriod is not null || body.SwingRights?.Any(r => r.FirstPeriod is not null) == true)
            throw new MarketDataException("gas_amendment_swing_split", Message("gas_amendment_swing_split")!);
    }
    // Returns the shared period the amendment would hold a cut swing period in, when it chooses one (D508), for its preview.
    internal static async Task<JsonElement?> Require(NpgsqlConnection c, Guid catalog, GasCompositionRequest body, DateTimeOffset at, CancellationToken ct)
    {
        if (body.AmendmentPolicy is not (Policy or RunningPolicy) || body.TradeId is not { } trade || body.BindingId is not { } binding || body.ExpectedRevision is not { } revision ||
         string.IsNullOrWhiteSpace(body.Reason) || body.Reason.Trim().Length is < 1 or > 500 || (body.AmendmentPolicy == RunningPolicy) != (body.EffectiveDay is not null))
            throw new MarketDataException("gas_amendment_input", Message("gas_amendment_input")!);
        DateOnly? effective = null;
        if (body.EffectiveDay is { } stated)
        {
            if (!DateOnly.TryParseExact(stated, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day))
                throw new MarketDataException("gas_amendment_effective", Message("gas_amendment_effective")!);
            effective = day;
        }
        if (await Refusal(c, catalog, trade, binding, revision, at, ct, effective) is { } code) throw new MarketDataException(code, Message(code) ?? "The gas amendment is unavailable.");
        if (effective is not { } cut) { RequireNoSwingStatement(body); return null; }
        if (body.SwingRights is { Length: > 1 }) throw new MarketDataException("swing_right", "Select at most one physical swing right.");
        var split = await SwingSplit(c, catalog, trade, binding, revision, at, cut, body, ct);
        if (split.GetProperty("refusal") is { ValueKind: JsonValueKind.Object } refusal)
            throw new TicketFieldException(refusal.Text("code"), SplitRefusal(refusal), null, refusal.Text("field"));
        return body.SharedSwingPeriod is null ? null : split.GetProperty("proposal");
    }
    // The swing period the effective day cuts, the statements each binding owes for it, the budgets the amendment may choose for
    // it and the first refusal of the terms' swing statements and choice, which the native writer applies to the same command.
    static async Task<JsonElement> SwingSplit(NpgsqlConnection c, Guid catalog, Guid trade, Guid binding, int revision, DateTimeOffset at, DateOnly effective,
     GasCompositionRequest terms, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT security.gas_swing_split($1,$2,$3,$4,$5,$6,$7::jsonb)::text", catalog, trade, revision, binding, at, effective,
         JsonSerializer.Serialize(terms, GasCompositionStore.Json));
        return JsonSerializer.Deserialize<JsonElement>((string)(await q.ExecuteScalarAsync(ct))!);
    }
    // What the ticket shows of a cut swing period, with a pro rata suggestion of each binding's share of its per-period totals
    // by the gas days it holds, for review. Nothing is recorded; a change count is never suggested. The successor's remainder
    // is suggested only when its right limits the period as the cut right does and its source holds every day after the kept
    // ones: otherwise the remainder is not a share of its own first period.
    internal static async Task<object> Split(NpgsqlConnection c, Guid catalog, TicketAmendRequest body, DateTimeOffset at, CancellationToken ct)
    {
        if (body.Policy != RunningPolicy || body.EffectiveDay is null || !DateOnly.TryParseExact(body.EffectiveDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var effective))
            throw new MarketDataException("gas_amendment_effective", Message("gas_amendment_effective")!);
        var terms = Terms(body with { SwingSplit = null }, Guid.Empty);
        var split = await SwingSplit(c, catalog, body.TradeId, body.BindingId, body.ExpectedRevision, at, effective, terms, ct);
        var cut = split.GetProperty("cut");
        // A refused extension of a cut term belongs to the split itself; a statement still missing is what the fields ask for.
        var refusal = split.GetProperty("refusal") is { ValueKind: JsonValueKind.Object } refused && refused.Text("code") == "gas_amendment_swing_extension"
         ? new { code = refused.Text("code"), message = SplitRefusal(refused) } : null;
        // The budgets the amendment may choose for the cut period (D508): it chooses one, and none is selected for it.
        var budgets = split.GetProperty("budgets").EnumerateArray().Select(b => b.GetString()!).ToArray();
        if (cut.ValueKind != JsonValueKind.Object) return new { cut = (object?)null, kept = Array.Empty<string>(), successor = Array.Empty<string>(), budgets, suggestion = (object?)null, withheld = (string?)null, refusal };
        var fields = split.GetProperty("fields");
        string[] Names(string part) => [.. fields.GetProperty(part).EnumerateArray().Select(f => f.GetString()!)];
        object? suggestion = null;
        // A pro rata share needs the right's own total for a whole period the cut binding governs. A period cut before keeps
        // each binding's share, and a binding's stated share or part of a period has no pro rata base: none is suggested, and
        // the answer names why.
        var whole = cut.GetProperty("periodDays").GetInt32() == cut.GetProperty("calendarDays").GetInt32() && !cut.GetProperty("stated").GetBoolean();
        var withheld = cut.Text("totalBasis") != "per_period_v1" ? null : !cut.GetProperty("keptCut").GetBoolean() ? "period_already_cut" : !whole ? "stated_share" : null;
        if (cut.Text("totalBasis") == "per_period_v1" && withheld is null)
        {
            var shares = new[] { "totalMinimum", "totalMaximum" }.Where(k => cut.OptionalText(k) is not null).ToDictionary(k => k, k =>
            {
                if (!SignedRatio.TryParse(cut.Text(k), out var total)) throw new MarketDataException("swing_split", "The period total is not an exact quantity.");
                return SwingPeriodSplit.ProRata(total, cut.GetProperty("keptDays").GetInt32(), cut.GetProperty("periodDays").GetInt32());
            });
            // A successor that states no first period, such as one whose own term limits are its share, has none to suggest.
            var right = Names("successor").Length > 0 && terms.SwingRights is [var stated] ? stated : null;
            var source = right is null ? null : terms.PhysicalSides.SingleOrDefault(p => p.Code == right.Side);
            // The successor holds every day of the period after the kept ones, to the period's own last day.
            var through = DateWorkspace.Date(cut.Text("periodEnd")).AddDays(1);
            var held = source is null ? 0 : Math.Max(0, Min(DateWorkspace.Date(source.DeliveryTo), through).DayNumber - Max(DateWorkspace.Date(source.DeliveryFrom), effective).DayNumber);
            var shaped = right is not null && right.LimitPeriod == cut.Text("limitPeriod") && right.TotalBasis == cut.Text("totalBasis") &&
             (right.TotalMinimum is not null) == (cut.OptionalText("totalMinimum") is not null) && (right.TotalMaximum is not null) == (cut.OptionalText("totalMaximum") is not null) &&
             right.ChangeCount.HasValue == (cut.GetProperty("changeCount").ValueKind != JsonValueKind.Null);
            var remaining = held == cut.GetProperty("periodDays").GetInt32() - cut.GetProperty("keptDays").GetInt32();
            var alike = shaped && remaining;
            // Rounded shares of totals close together can span less than one planning step (D457), which a statement may not:
            // that side's suggestion is withheld and named, never adjusted.
            bool Spaced(Func<(SignedRatio Kept, SignedRatio Successor), SignedRatio> part, string? step) =>
             shares.Count < 2 || !SignedRatio.TryParse(step ?? "", out var unit) || (part(shares["totalMaximum"]) - part(shares["totalMinimum"])).CompareTo(unit) >= 0;
            var keptSpaced = Spaced(s => s.Kept, cut.Text("planningStep"));
            var successorSpaced = Spaced(s => s.Successor, right?.PlanningStep);
            suggestion = new
            {
                kept = keptSpaced ? shares.ToDictionary(s => s.Key, s => HalfEven18.Report(s.Value.Kept)) : null,
                successor = alike && successorSpaced ? shares.ToDictionary(s => s.Key, s => HalfEven18.Report(s.Value.Successor)) : null,
                belowStep = new[] { keptSpaced ? null : "kept", alike && !successorSpaced ? "successor" : null }.OfType<string>().ToArray(),
                // Why the successor has no share of this period's total: its right limits periods another way, or its source does
                // not hold exactly the period's days after the kept ones, such as a first period in another period still in question.
                successorWithheld = right is null ? null : !shaped ? "other_shape" : !remaining ? "other_days" : null
            };
        }
        return new { cut = JsonNode.Parse(cut.GetRawText()), kept = Names("kept"), successor = Names("successor"), budgets, suggestion, withheld, refusal };
    }
    static DateOnly Min(DateOnly a, DateOnly b) => a < b ? a : b;
    static DateOnly Max(DateOnly a, DateOnly b) => a > b ? a : b;
    internal static GasCompositionRequest Terms(TicketAmendRequest body, Guid operation, bool retained = false)
    {
        var terms = GasTicket.Request(body.Draft, body.Context.SnapshotId,
         body.Context.KnowledgeMode ?? throw new MarketDataException("ticket_input", "Supply the amendment knowledge mode."), operation, body.DefinitionRevisionId, retained) with
        { TradeId = body.TradeId, BindingId = body.BindingId, ExpectedRevision = body.ExpectedRevision, Reason = body.Reason, AmendmentPolicy = body.Policy, EffectiveDay = body.EffectiveDay };
        if (body.SwingSplit is not { } split) return terms;
        // A shared budget is named by the cut period alone; statements sent with it are kept, so the backend refuses both.
        if (split.Shared is true) terms = terms with { SharedSwingPeriod = new(split.PeriodFrom) };
        // The successor states its first period inside its restated right; the kept binding's share goes with the amendment.
        int? Count(TicketSwingShare share, string field) => share.ChangeCount is not { } text ? null :
         int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count :
         throw new TicketFieldException("gas_amendment_swing_split", "Enter a nonnegative whole number of changed days.", null, field);
        if (split.Successor is { } successor && terms.SwingRights is [var right])
            terms = terms with { SwingRights = [right with { FirstPeriod = new(successor.TotalMinimum, successor.TotalMaximum, Count(successor, "firstPeriod.changeCount")) }] };
        else if (split.Successor is not null)
            throw new TicketFieldException("gas_amendment_swing_split", Message("gas_amendment_swing_split")!, null, "firstPeriod");
        return split.Kept is { } kept ? terms with { KeptSwingPeriod = new(split.PeriodFrom, kept.TotalMinimum, kept.TotalMaximum, Count(kept, "keptSwingPeriod.changeCount")) } : terms;
    }
}
