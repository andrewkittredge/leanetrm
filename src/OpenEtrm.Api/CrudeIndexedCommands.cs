using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenEtrm.Api;

// Bind the typed contract without rewriting the raw journal payload. Replay is
// looked up before new-command validation so predecessor wire forms still return
// their exact first outcome (including noncanonical UUID casing and numeric text).
public sealed class CrudeIndexedRequest<T>(JsonElement raw) where T:CrudeIndexedCommand
{
    public JsonElement Raw { get; }=raw;
    public void Validate() => _=Raw.Deserialize<T>(JsonSerializerOptions.Web)??throw new JsonException("Missing cash command.");
    public static async ValueTask<CrudeIndexedRequest<T>> BindAsync(HttpContext context)
    {
        using var document=await JsonDocument.ParseAsync(context.Request.Body,new(){MaxDepth=32,AllowDuplicateProperties=false},context.RequestAborted);
        return new(document.RootElement.Clone());
    }
}

// These are the ordinary UI and assistant contracts. Decimal values and instants
// retain their entered text so native admission can reject precision loss.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public abstract record CrudeIndexedCommand
{
    [JsonRequired] public required FacilityQuantityContext Context { get; init; }
    [JsonRequired] public required Guid TradeId { get; init; }
    [JsonRequired] public required int ExpectedRevision { get; init; }
    [JsonRequired] public required int ExpectedVersion { get; init; }
    [JsonRequired] public required Guid OperationId { get; init; }
    [JsonRequired] public required string BusinessKey { get; init; }
    [JsonRequired] public required string Profile { get; init; }
    [JsonRequired] public required string EffectiveAt { get; init; }
    [JsonRequired] public required string Evidence { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? PreviewHash { get; init; }
    public JsonElement Payload() => JsonSerializer.SerializeToElement(this, GetType(), JsonSerializerOptions.Web);
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedReceiptCommand : CrudeIndexedCommand
{
    [JsonRequired] public required string Quantity { get; init; }
    [JsonRequired] public required bool TitleTransferred { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedDeterminationCommand : CrudeIndexedCommand
{
    [JsonRequired] public required Guid ReceiptId { get; init; }
    [JsonRequired] public required string Stage { get; init; }
    [JsonRequired] public required string DueAt { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedDocumentCommand : CrudeIndexedCommand
{
    [JsonRequired] public required Guid[] DeterminationIds { get; init; }
    [JsonRequired] public required Guid[] Adjusts { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedAllocation([property:JsonRequired] Guid DeterminationId, [property:JsonRequired] string Amount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedPaymentCommand : CrudeIndexedCommand
{
    [JsonRequired] public required string Amount { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public Guid? DeterminationId { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public CrudeIndexedAllocation[]? Allocations { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedCreditCommand : CrudeIndexedCommand
{
    [JsonRequired] public required Guid PayableId { get; init; }
    [JsonRequired] public required Guid ReceivableId { get; init; }
    [JsonRequired] public required string Amount { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedFeeInvoiceCommand : CrudeIndexedCommand
{
    [JsonRequired] public required Guid ReceiptId { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedFeePaymentCommand : CrudeIndexedCommand
{
    [JsonRequired] public required Guid InvoiceId { get; init; }
    [JsonRequired] public required string Amount { get; init; }
}
