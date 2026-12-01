using System.Text.Json;
using System.Text.Json.Serialization;

namespace OpenEtrm.Api;

// Bind the typed contract without rewriting the raw journal payload. Replay is
// looked up before new-command validation so predecessor wire forms still return
// their exact first outcome (including noncanonical UUID casing and numeric text).
public sealed class ReviewedCashRequest<T>(JsonElement raw) where T : ReviewedCashCommand
{
    public JsonElement Raw { get; } = raw;
    public void Validate() => _ = Raw.Deserialize<T>(JsonSerializerOptions.Web) ?? throw new JsonException("Missing cash command.");
    public static async ValueTask<ReviewedCashRequest<T>> BindAsync(HttpContext context)
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, new() { MaxDepth = 32, AllowDuplicateProperties = false }, context.RequestAborted);
        return new(document.RootElement.Clone());
    }
}

// These are the ordinary UI and assistant contracts. Decimal values and instants
// retain their entered text so native admission can reject precision loss.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public abstract record ReviewedCashCommand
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
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? PreviewHash { get; init; }
    public JsonElement Payload() => JsonSerializer.SerializeToElement(this, GetType(), JsonSerializerOptions.Web);
}
