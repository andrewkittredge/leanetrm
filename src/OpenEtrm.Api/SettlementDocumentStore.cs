using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Settlement;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettlementDocumentCurrency(Guid CatalogId, Guid RevisionId, string Code);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettlementDocumentPreviewRequest(FuturesReadRequest Context, string Month, Guid LegalEntityId, Guid CounterpartyId, string AgreementCode,
    SettlementDocumentCurrency Currency, Guid SeriesId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettlementDocumentIssueRequest(SettlementDocumentPreviewRequest Preview, Guid OperationId, string PreviewHash, string ContentDigest,
    [property: JsonRequired] Guid? ExpectedPreviousId, string Evidence);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SettlementDocumentReadRequest(FuturesReadRequest Context, string Month, Guid? LegalEntityId, Guid? CounterpartyId);

// Counterparty documents (D523): the numbered invoice or net statement of one statement and currency. The statement names
// the next document; the database assembles it from the issued trade bills, allocates its number in the series and keeps it
// immutable. A document records which bills it covers and creates no payable.
public sealed class SettlementDocumentStore(PreviewDatabase database, SettlementStatementStore statements)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static MarketDataException Error(string code) => new(code, SettlementStatementStore.Refusal(code));

    sealed record Prepared(JsonElement Draft, string Hash, string Digest, Guid? PreviousId, Guid ContextId);

    async Task<Prepared> Prepare(NpgsqlConnection c, InputFrame frame, SettlementDocumentPreviewRequest request, CancellationToken ct)
    {
        // A preview is the review of an issue, so it reads working data only.
        if (request.Context is not { KnowledgeMode: "current", ContextId: null })
            throw new MarketDataException("historical_read_only", "Return to working data to preview the next document.");
        if (request.Currency is null || request.AgreementCode is null) throw Error("settlement_document_input");
        var month = SettlementStatementStore.Month(request.Month);
        var context = frame.ContextId ?? throw new MarketDataException("settlement_statement_context", "Retain the certified statement context.");
        // The statement must name this document: a statement that is refused, or a currency with nothing to document, has none.
        var (scopes, _, _) = await statements.Assess(c, frame, month, request.LegalEntityId, request.CounterpartyId, ct);
        var scope = scopes.SingleOrDefault(s => (s.LegalEntityId, s.CounterpartyId, s.Scope.AgreementCode) ==
            (request.LegalEntityId, request.CounterpartyId, request.AgreementCode))?.Scope ?? throw Error("settlement_document_input");
        if (scope.Refusal is { } refusal) throw Error(refusal);
        if (scope.Terms is { } terms && SettlementTermsPolicy.DocumentKind(terms.Procedure) is null) throw Error("settlement_document_procedure");
        var currency = new ReferenceKey(new(request.Currency.CatalogId, request.Currency.RevisionId), request.Currency.Code);
        // With no line yet in the currency, an original still waits for the bills the statement misses.
        var next = scope.Next.SingleOrDefault(n => n.Currency == currency) ?? throw Error(
            scope.State == CounterpartyStatement.Incomplete && !scope.Documents.Any(d => d.Currency == currency) ? "settlement_statement_incomplete" : "settlement_document_empty");
        if (next.Refusal is { } blocked) throw Error(blocked);

        var draft = await LifecycleNative.Read(c, "SELECT security.preview_counterparty_document($1,$2,$3,$4::jsonb)::text", ct,
            database.Manifest.CatalogId, context, frame.At, JsonSerializer.Serialize(request, Json));
        var model = draft.GetProperty("model");
        // The database assembled the very document the statement names.
        if (model.Text("kind") != next.Kind || model.GetProperty("ordinal").GetInt32() != next.Ordinal || model.OptionalId("previousId") != next.PreviousId)
            throw Error("settlement_document_conflict");
        var digest = draft.Text("digest");
        var hash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            request.Month, request.LegalEntityId, request.CounterpartyId, request.AgreementCode, request.Currency, request.SeriesId, frame.Id, frame.At,
            next.Kind, next.Ordinal, next.PreviousId, digest
        }, Json)));
        return new(draft, hash, digest, next.PreviousId, context);
    }

    public async Task<object> Preview(NpgsqlConnection c, InputFrame frame, SettlementDocumentPreviewRequest request, CancellationToken ct)
    {
        var p = await Prepare(c, frame, request, ct);
        return new
        {
            document = p.Draft.GetProperty("model"), nextNumber = p.Draft.Text("nextNumber"), previewHash = p.Hash, contentDigest = p.Digest,
            scope = "commercial_document_only"
        };
    }

    public async Task<object> Issue(NpgsqlConnection c, InputFrame frame, SettlementDocumentIssueRequest request, CancellationToken ct)
    {
        var body = request.Preview is { Context: not null } preview ? preview : throw Error("settlement_document_input");
        if (body.Context is not { Convention: PhysicalGasStore.Convention, KnowledgeMode: "current", ContextId: null })
            throw new MarketDataException("historical_read_only", "Return to working data before issuing a document.");
        var payload = JsonSerializer.Serialize(request, Json);
        // The replay takes the billing lock, so nothing is issued between it and this operation's own issue.
        await using (var replay = ScheduleStore.Command(c, "SELECT security.replay_counterparty_document($1,$2,$3::jsonb)::text",
            database.Manifest.CatalogId, request.OperationId, payload))
            if (await replay.ExecuteScalarAsync(ct) is string old) return JsonSerializer.Deserialize<JsonElement>(old);
        var p = await TradingBookingRead.Run(database, c, frame, (_, pinned) => Prepare(c, pinned, body, ct), ct);
        if (p.Hash != request.PreviewHash || p.Digest != request.ContentDigest) throw Error("settlement_document_stale_preview");
        if (request.ExpectedPreviousId != p.PreviousId) throw Error("settlement_document_conflict");
        await using var command = ScheduleStore.Command(c, "SELECT security.issue_counterparty_document($1,$2::jsonb,$3,$4)::text",
            database.Manifest.CatalogId, payload, frame.At, p.ContextId);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }

    // The month's documents the view sees, exactly as issued.
    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, SettlementDocumentReadRequest request, CancellationToken ct)
    {
        var month = SettlementStatementStore.Month(request.Month);
        var context = frame.ContextId ?? throw new MarketDataException("settlement_statement_context", "Retain the certified statement context.");
        object Optional(Guid? id) => id is { } value ? value : DBNull.Value;
        var read = await LifecycleNative.Read(c, "SELECT security.read_counterparty_documents($1,$2,$3,$4,$5::uuid,$6::uuid)::text", ct,
            database.Manifest.CatalogId, context, frame.At, month, Optional(request.LegalEntityId), Optional(request.CounterpartyId));
        return new { month = request.Month, documents = read.GetProperty("documents"), later = read.GetProperty("later"), scope = "commercial_document_only" };
    }
}
