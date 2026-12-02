using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetReadRequest(FuturesReadRequest Context, Guid? AgreementId, int? Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetPreviewRequest(FuturesReadRequest Context, string Kind, JsonElement Details);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetCommand(CrossNetPreviewRequest Preview, Guid OperationId, string PreviewHash);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetMember(Guid TradeId, int Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetAgreementDetails(Guid AgreementId, [property: JsonRequired] int ExpectedRevision, string Name, string Evidence,
    string FromAt, string UntilAt, [property: JsonRequired] bool Active, string Policy, Guid SourceId, string SourceCode, string SourceName, ImmutableArray<CrossNetMember> Members);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetVersion(Guid TradeId, int Revision, int Version);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetLine(Guid TradeId, Guid DeterminationId, string Amount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrossNetPaymentDetails(Guid AgreementId, int AgreementRevision, [property: JsonRequired] Guid? PaymentId, [property: JsonRequired] int ExpectedPaymentRevision,
    string Policy, ReferenceKey Currency, string Amount, string EffectiveAt, string Reference, string Evidence,
    ImmutableArray<CrossNetVersion> Versions, ImmutableArray<CrossNetLine> Allocations);

// Native records own eligibility, current heads and publication. The managed
// calculation supplies the exact review used by UI and other authorized callers.
public sealed class CrossTradeNettingStore(PreviewDatabase database)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    Guid Catalog => database.Manifest.CatalogId;
    static int Int(JsonElement r, string field) => int.Parse(r.Text(field), CultureInfo.InvariantCulture);
    static DateTimeOffset At(JsonElement r, string field) => TradingInstant.Parse(r.Text(field), "netting_instant");
    static MarketDataException Error(string code, string text) => new("netting_" + code, text);
    static T Details<T>(JsonElement value)
    {
        try { return value.Deserialize<T>(Json) ?? throw Error("input", "Supply the complete selected terms."); }
        catch (JsonException e) { throw new MarketDataException("netting_input", "Supply the complete selected terms.", e); }
    }
    static bool Named(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value.Trim(' ').Length <= maximum;
    static string Hash(object value) => Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value, Json)));
    static ReferenceKey Currency(JsonElement r) => new(new(r.Id("reference_catalog_id"), r.Id("reference_revision_id")), r.Text("currency_code"));
    sealed record WriteAdmission(Guid Catalog, Guid Operation, string Body, string Permission, DateTimeOffset Until) : ICommitAdmission
    {
        public async Task RequireCommit(NpgsqlConnection c, CancellationToken ct)
        {
            await using var q = ScheduleStore.Command(c, "SELECT settlement_data.cross_net_finish($1,$2,$3::jsonb,$4,$5)", Catalog, Operation, Body, Permission, Until);
            await q.ExecuteNonQueryAsync(ct);
        }
    }
    async Task ReadAuthority(NpgsqlConnection c, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT settlement_data.futures_margin_preview_authority($1)", Catalog);
        var until = new DateTimeOffset((DateTime)(await q.ExecuteScalarAsync(ct))!);
        database.RegisterCommitAdmission(c, new LifecycleReadAdmission(Catalog, until));
    }
    Task<JsonElement> State(NpgsqlConnection c, Guid agreement, int revision, CancellationToken ct) =>
        LifecycleNative.Read(c, "SELECT settlement_data.cross_net_read($1,$2,$3)::text", ct, Catalog, agreement, revision);
    static ImmutableArray<SwapNetCandidate> Candidates(JsonElement state)
    {
        var result = ImmutableArray.CreateBuilder<SwapNetCandidate>();
        var agreement = state.GetProperty("agreement"); var catalog = agreement.Id("catalog_id");
        foreach (var member in state.GetProperty("members").EnumerateArray())
        {
            var cash = member.GetProperty("state");
            foreach (var d in cash.GetProperty("determinations").EnumerateArray())
            {
                var o = cash.GetProperty("occurrences").EnumerateArray().Single(o => o.Id("id") == d.Id("occurrence_id"));
                var head = member.GetProperty("origins").EnumerateArray().Single(r => Int(r, "revision") == Int(o, "origin_revision"));
                var currency = Currency(o);
                var applied = cash.GetProperty("allocations").EnumerateArray().Where(a => a.Id("determination_id") == d.Id("id"))
                    .Aggregate(ExactMoney.Parse("0", currency), (sum, a) => sum.Add(ExactMoney.Parse(a.Text("amount"), currency)));
                result.Add(new(member.Id("tradeId"), new(d.Id("id"), Int(o, "membership_ordinal"),
                    DateWorkspace.Date(o.Text("delivery_from")), DateWorkspace.Date(o.Text("delivery_to")), Int(d, "ordinal"), At(d, "due_at"),
                    ExactMoney.Parse(d.Text("contribution"), currency), applied),
                    new(new(catalog, head.Id("legal_entity_id"), Int(head, "legal_entity_revision")),
                        new(catalog, head.Id("counterparty_id"), Int(head, "counterparty_revision")),
                        new(currency, Int(o, "decimal_places"), CashTieRule.ToEven, o.Text("rounding_policy")),
                        o.Text("due_policy"), o.Text("recognition_policy"), o.Text("correction_policy"))));
            }
        }
        return result.ToImmutable();
    }
    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, CrossNetReadRequest request, CancellationToken ct)
    {
        await ReadAuthority(c, ct);
        if (request.AgreementId is not { } id)
            return await LifecycleNative.Read(c, "SELECT settlement_data.cross_net_directory($1)::text", ct, Catalog);
        var state = await State(c, id, request.Revision ?? throw Error("input", "Select an exact agreement revision."), ct);
        return new
        {
            agreement = state.GetProperty("agreement"),
            versions = state.GetProperty("members").EnumerateArray().Select(m => new CrossNetVersion(m.Id("tradeId"), Int(m.GetProperty("head"), "revision"), Int(m.GetProperty("state"), "version"))),
            obligations = Candidates(state).Select(x => new
            {
                tradeId = x.TradeId,
                determinationId = x.Contribution.Id,
                dueAt = x.Contribution.DueAt,
                currency = x.Contribution.Amount.Currency,
                amount = x.Contribution.Amount.ToExactString(),
                outstanding = x.Contribution.Outstanding.ToExactString(),
                membershipOrdinal = x.Contribution.MembershipOrdinal,
                deliveryFrom = x.Contribution.DeliveryFrom,
                deliveryTo = x.Contribution.DeliveryTo,
                decimalPlaces = x.Terms.Rounding.DecimalPlaces
            }),
            payments = state.GetProperty("payments").EnumerateArray().Select(p => new
            {
                id = p.Id("id"),
                agreementRevision = Int(p, "agreement_revision"),
                reference = p.Text("source_reference"),
                observedAt = At(p, "observed_at"),
                currency = Currency(p),
                amount = p.Text("amount"),
                events = p.GetProperty("events").EnumerateArray().Select(e => new
                {
                    revision = Int(e, "revision"),
                    kind = e.Text("kind"),
                    effectiveAt = At(e, "effective_at"),
                    evidence = e.Text("evidence"),
                    allocations = e.GetProperty("lines").EnumerateArray().Select(l => new CrossNetLine(l.Id("trade_id"), l.Id("determination_id"), l.Text("amount")))
                })
            })
        };
    }
    sealed record Prepared(Guid ContextId, string Hash, object Review);
    async Task<Prepared> Prepare(NpgsqlConnection c, InputFrame frame, CrossNetPreviewRequest request, CancellationToken ct)
    {
        if (request.Context.Convention != SwapStore.Convention) throw Error("context", "Select the financial swap context.");
        var context = frame.ContextId ?? throw Error("context", "Retain the selected source context.");
        if (request.Kind == "agreement")
        {
            var d = Details<CrossNetAgreementDetails>(request.Details);
            if (d.AgreementId == Guid.Empty || d.SourceId == Guid.Empty || !Named(d.SourceCode, 100) || !Named(d.SourceName, 120) || d.ExpectedRevision < 0 || d.Policy != CrossTradeSwapNetting.Policy || !Named(d.Name, 120) || !Named(d.Evidence, 500) ||
                d.Members.IsDefault || d.Members.Any(m => m is null) || d.Members.Length is < 2 or > 256 || d.Members.Select(m => m.TradeId).Distinct().Count() != d.Members.Length)
                throw Error("agreement", "Name the agreement, record its eligibility evidence and select at least two distinct trades.");
            var from = TradingInstant.Parse(d.FromAt, "netting_instant"); var until = TradingInstant.Parse(d.UntilAt, "netting_instant");
            if (from >= until || from > frame.At) throw Error("agreement", "Select an effective agreement interval beginning no later than this view.");
            await using (var acknowledgement = ScheduleStore.Command(c, "SELECT settlement_data.cross_net_agreement_ack($1,$2::jsonb)::text", Catalog, request.Details.GetRawText()))
            {
                if (await acknowledgement.ExecuteScalarAsync(ct) is string fact)
                {
                    var acknowledgedHash = Hash(new { request, fact });
                    return new(context, acknowledgedHash, new { previewHash = acknowledgedHash, kind = request.Kind, acknowledged = true, tradeCount = d.Members.Length });
                }
            }
            var directory = await LifecycleNative.Read(c, "SELECT settlement_data.cross_net_directory($1)::text", ct, Catalog);
            var selected = d.Members.Select(m => directory.GetProperty("trades").EnumerateArray().SingleOrDefault(t => t.Id("trade_id") == m.TradeId && Int(t, "revision") == m.Revision)).ToArray();
            if (selected.Any(t => t.ValueKind != JsonValueKind.Object)) throw Error("trade_revision", "Refresh the selected trades before enrolling them.");
            var parties = selected.Select(t => string.Join(':', new[] { "legal_entity_id", "legal_entity_revision", "counterparty_id", "counterparty_revision" }.Select(k => t.Text(k)))).Distinct().ToArray();
            if (parties.Length != 1 || parties[0].Contains("null")) throw Error("parties", "All enrolled trades must have identical exact legal parties.");
            var hash = Hash(new { request, frame.Id, frame.At, selected });
            return new(context, hash, new { previewHash = hash, kind = request.Kind, agreement = d, tradeCount = selected.Length });
        }
        if (request.Kind is not ("record" or "amend" or "reverse")) throw Error("input", "Select a supported netting operation.");
        var terms = Details<CrossNetPaymentDetails>(request.Details);
        if (terms.Policy != CrossTradeSwapNetting.Policy || terms.Allocations.IsDefault || terms.Allocations.Any(l => l is null) || terms.Versions.IsDefault || !Named(terms.Reference, 200) || terms.ExpectedPaymentRevision < 0 || terms.Versions.Any(v => v is null || v.Revision < 1 || v.Version < 0) || !Named(terms.Evidence, 500))
            throw Error("input", "Retain explicit allocations, evidence and reviewed versions.");
        var effective = TradingInstant.Parse(terms.EffectiveAt, "netting_instant");
        if (effective > frame.At) throw Error("effective_time", "The observed settlement cannot be later than the selected view.");
        var state = await State(c, terms.AgreementId, terms.AgreementRevision, ct);
        var candidates = Candidates(state); var a = state.GetProperty("agreement");
        if (terms.Allocations.Length > 256 || terms.Allocations.Select(l => l.DeterminationId).Distinct().Count() != terms.Allocations.Length)
            throw Error("allocation", "Select each gross obligation once.");
        if (request.Kind == "record")
        {
            var prior = state.GetProperty("payments").EnumerateArray().SingleOrDefault(p => p.Id("source_id") == a.Id("source_id") && p.Text("source_reference") == terms.Reference.Trim(' ') && At(p, "observed_at") == effective);
            if (prior.ValueKind == JsonValueKind.Object)
            {
                var original = prior.GetProperty("events").EnumerateArray().First().GetProperty("lines").EnumerateArray().ToArray();
                if (prior.GetProperty("events").EnumerateArray().First().Text("evidence") != terms.Evidence.Trim(' ') || Int(prior, "agreement_revision") != terms.AgreementRevision || ExactMoney.Parse(prior.Text("amount"), Currency(prior)) != ExactMoney.Parse(terms.Amount, terms.Currency) || original.Length != terms.Allocations.Length ||
                    original.Any(l => !terms.Allocations.Any(x => x.TradeId == l.Id("trade_id") && x.DeterminationId == l.Id("determination_id") && ExactMoney.Parse(x.Amount, terms.Currency) == ExactMoney.Parse(l.Text("amount"), terms.Currency))))
                    throw Error("payment_evidence_conflict", "This source reference already identifies a different recorded payment. Reverse and replace incorrect cash explicitly.");
                var acknowledgedHash = Hash(new { request, prior });
                return new(context, acknowledgedHash, new { previewHash = acknowledgedHash, kind = request.Kind, acknowledged = true, netCash = "0", paymentId = prior.Id("id") });
            }
        }
        var previous = ImmutableArray<CrossNetLine>.Empty;
        var amount = ExactMoney.Parse(terms.Amount, terms.Currency);
        if (terms.PaymentId is { } paymentId)
        {
            var p = state.GetProperty("payments").EnumerateArray().SingleOrDefault(p => p.Id("id") == paymentId);
            if (p.ValueKind != JsonValueKind.Object) throw Error("payment_conflict", "Select an available recorded group payment.");
            if (request.Kind == "record") throw Error("input", "A new payment has no existing payment identity.");
            if (p.Text("source_reference") != terms.Reference.Trim(' ') || amount != ExactMoney.Parse(p.Text("amount"), Currency(p)) || Int(p, "agreement_revision") != terms.AgreementRevision) throw Error("cash_identity", "Retain the original cash and agreement identity.");
            var acknowledged = p.GetProperty("events").EnumerateArray().FirstOrDefault(e => e.Text("kind") == request.Kind && At(e, "effective_at") == effective && e.Text("evidence") == terms.Evidence.Trim(' ') &&
                e.GetProperty("lines").GetArrayLength() == terms.Allocations.Length && e.GetProperty("lines").EnumerateArray().All(l => terms.Allocations.Any(x => x.TradeId == l.Id("trade_id") && x.DeterminationId == l.Id("determination_id") && ExactMoney.Parse(x.Amount, terms.Currency) == ExactMoney.Parse(l.Text("amount"), terms.Currency))));
            if (acknowledged.ValueKind == JsonValueKind.Object)
            {
                var acknowledgedHash = Hash(new { request, acknowledged });
                return new(context, acknowledgedHash, new { previewHash = acknowledgedHash, kind = request.Kind, acknowledged = true, netCash = "0", paymentId });
            }
            var e = p.GetProperty("events").EnumerateArray().Last();
            if (Int(e, "revision") != terms.ExpectedPaymentRevision || e.Text("kind") == "reverse") throw Error("payment_conflict", "Refresh the payment's current application revision.");
            previous = [.. e.GetProperty("lines").EnumerateArray().Select(l => new CrossNetLine(l.Id("trade_id"), l.Id("determination_id"), l.Text("amount")))];
            if (amount != ExactMoney.Parse(p.Text("amount"), Currency(p))) throw Error("cash_identity", "An application repair preserves the observed cash amount and currency.");
        }
        else if (request.Kind != "record") throw Error("input", "Select the original payment.");
        if (request.Kind == "record" && terms.PaymentId is not null) throw Error("input", "A new observed payment has no existing payment ID.");
        var affected = terms.Allocations.Select(x => x.TradeId).Concat(previous.Select(x => x.TradeId)).ToHashSet();
        if (terms.Versions.Select(v => v.TradeId).Distinct().Count() != terms.Versions.Length || !affected.SetEquals(terms.Versions.Select(v => v.TradeId)))
            throw Error("scope", "Retain exactly the affected trade versions.");
        foreach (var v in terms.Versions)
        {
            var m = state.GetProperty("members").EnumerateArray().SingleOrDefault(m => m.Id("tradeId") == v.TradeId);
            if (m.ValueKind != JsonValueKind.Object || (Int(m.GetProperty("head"), "revision") != v.Revision || request.Kind != "reverse" && Int(m, "tradeRevision") != v.Revision) || Int(m.GetProperty("state"), "version") != v.Version)
                throw Error("stale_preview", "The selected trade balances changed. Refresh and review again.");
        }
        SwapNetPlan? plan = null;
        if (request.Kind != "reverse")
        {
            var chosen = terms.Allocations.Select(l =>
            {
                var x = candidates.SingleOrDefault(x => x.TradeId == l.TradeId && x.Contribution.Id == l.DeterminationId) ?? throw Error("scope", "Select an eligible native obligation.");
                var old = previous.SingleOrDefault(p => p.DeterminationId == l.DeterminationId);
                return old is null ? x : x with { Contribution = x.Contribution with { Applied = x.Contribution.Applied.Subtract(ExactMoney.Parse(old.Amount, terms.Currency)) } };
            }).ToImmutableArray();
            if (!a.GetProperty("active").GetBoolean()) throw Error("agreement", "The agreement is withdrawn.");
            plan = CrossTradeSwapNetting.Calculate(new(terms.AgreementId, terms.AgreementRevision,
                new(Catalog, a.Id("legal_entity_id"), Int(a, "legal_entity_revision")), new(Catalog, a.Id("counterparty_id"), Int(a, "counterparty_revision")),
                At(a, "from_at"), At(a, "until_at"), [.. state.GetProperty("members").EnumerateArray().Select(m => m.Id("tradeId"))]),
                chosen, [.. terms.Allocations.Select(l => new SwapNetAllocation(l.DeterminationId, ExactMoney.Parse(l.Amount, terms.Currency)))], amount, effective, terms.Policy);
        }
        else if (!terms.Allocations.IsEmpty) throw Error("reversal", "A group reversal derives its current applications.");
        var zero = ExactMoney.Parse("0", terms.Currency);
        var applications = previous.Select(l => l.DeterminationId).Concat(terms.Allocations.Select(l => l.DeterminationId)).Distinct().Order().Select(id =>
        {
            var candidate = candidates.Single(x => x.Contribution.Id == id);
            var old = previous.SingleOrDefault(l => l.DeterminationId == id);
            var next = terms.Allocations.SingleOrDefault(l => l.DeterminationId == id);
            var before = old is null ? zero : ExactMoney.Parse(old.Amount, terms.Currency);
            var after = next is null ? zero : ExactMoney.Parse(next.Amount, terms.Currency);
            var change = after.Subtract(before);
            return new
            {
                tradeId = candidate.TradeId,
                determinationId = id,
                priorApplication = before.ToExactString(),
                application = after.ToExactString(),
                change = change.ToExactString(),
                outstandingBefore = candidate.Contribution.Outstanding.ToExactString(),
                outstandingAfter = candidate.Contribution.Outstanding.Subtract(change).ToExactString()
            };
        }).ToArray();
        var reviewHash = Hash(new { request, frame.Id, frame.At, state });
        return new(context, reviewHash, new
        {
            previewHash = reviewHash,
            kind = request.Kind,
            currency = terms.Currency,
            grossPaid = plan?.GrossPaid.ToExactString(),
            grossReceived = plan?.GrossReceived.ToExactString(),
            netCash = request.Kind == "amend" ? "0" : request.Kind == "reverse" ? amount.Scale(ExactDecimal.Parse("-1")).ToExactString() : amount.ToExactString(),
            applications,
            effectiveAt = effective,
            remaining = plan?.Remaining.Select(r => new { determinationId = r.Id, amount = r.Outstanding.ToExactString() })
        });
    }
    public async Task<object> Preview(NpgsqlConnection c, InputFrame frame, CrossNetPreviewRequest request, CancellationToken ct)
    { await ReadAuthority(c, ct); return (await Prepare(c, frame, request, ct)).Review; }
    public async Task<object> Record(NpgsqlConnection c, InputFrame frame, CrossNetCommand request, CancellationToken ct)
    {
        if (request.Preview?.Context is not { Convention: SwapStore.Convention, KnowledgeMode: "current", ContextId: null } || request.OperationId == Guid.Empty)
            throw Error("input", "Use working data and retain the original request identity.");
        var permission = request.Preview.Kind == "agreement" ? "ManageNettingAgreements" : "RecordNetSettlements";
        var until = await LifecycleNative.Authority(c, Catalog, permission, ct);
        var amendUntil = await LifecycleNative.Authority(c, Catalog, "AmendTrade", ct); if (amendUntil < until) until = amendUntil;
        var body = JsonSerializer.Serialize(request, Json);
        database.RegisterCommitAdmission(c, new WriteAdmission(Catalog, request.OperationId, body, permission, until));
        await using (var q = ScheduleStore.Command(c, "SELECT settlement_data.cross_net_status($1,$2,$3::jsonb,$4)::text", Catalog, request.OperationId, body, until))
            if (await q.ExecuteScalarAsync(ct) is string prior) return JsonSerializer.Deserialize<JsonElement>(prior);
        var prepared = await TradingBookingRead.Run(database, c, frame, (_, pinned) => Prepare(c, pinned, request.Preview, ct), ct);
        if (prepared.Hash != request.PreviewHash && !JsonSerializer.SerializeToElement(prepared.Review, Json).TryGetProperty("acknowledged", out _)) throw Error("stale_preview", "The reviewed sources or balances changed. Review the current settlement.");
        await TradingContext.AdmitSource(database, c, prepared.ContextId, frame.At, frame.BusinessDate, ct);
        var function = request.Preview.Kind == "agreement" ? "save_netting_agreement" : "record_cross_net";
        return await LifecycleNative.Read(c, $"SELECT settlement_data.{function}($1,$2::jsonb,$3,$4,$5)::text", ct, Catalog, body, frame.At, prepared.ContextId, until);
    }
    sealed record StatusAdmission(Guid Catalog, Guid Operation, DateTimeOffset Until) : ICommitAdmission
    {
        public async Task RequireCommit(NpgsqlConnection c, CancellationToken ct)
        {
            await using var q = ScheduleStore.Command(c, "SELECT settlement_data.cross_net_status($1,$2,NULL,$3)", Catalog, Operation, Until);
            await q.ExecuteNonQueryAsync(ct);
        }
    }
    public async Task<object> Status(NpgsqlConnection c, Guid operation, CancellationToken ct)
    {
        var until = await LifecycleNative.Authority(c, Catalog, "ReadTrades", ct);
        database.RegisterCommitAdmission(c, new StatusAdmission(Catalog, operation, until));
        await using var q = ScheduleStore.Command(c, "SELECT settlement_data.cross_net_status($1,$2,NULL,$3)::text", Catalog, operation, until);
        return await q.ExecuteScalarAsync(ct) is string value ? JsonSerializer.Deserialize<JsonElement>(value) : new { found = false };
    }
}
