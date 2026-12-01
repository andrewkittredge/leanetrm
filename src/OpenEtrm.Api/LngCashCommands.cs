using System.Text.Json.Serialization;
namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashReadRequest([property: JsonRequired] FacilityQuantityContext Context, [property: JsonRequired] Guid TradeId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public abstract record LngCashCommand : ReviewedCashCommand;
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCertificateCommand : LngCashCommand
{
    [JsonRequired] public required string Stage { get; init; }
    [JsonRequired] public required string Quantity { get; init; }
    [JsonRequired] public required string QuantityCode { get; init; }
    [JsonRequired] public required string QuantityUnit { get; init; }
    [JsonRequired] public required string? ConversionCode { get; init; }
    [JsonRequired] public required Guid? PreviousCertificateId { get; init; }
    [JsonRequired] public required string Quality { get; init; }
    [JsonRequired] public required string QualityEvidence { get; init; }
    [JsonRequired] public required string CompletedAt { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashDeterminationCommand : LngCashCommand
{
    [JsonRequired] public required int Slot { get; init; }
    [JsonRequired] public required Guid CertificateId { get; init; }
    [JsonRequired] public required string DueAt { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashDocumentCommand : LngCashCommand
{
    [JsonRequired] public required int Slot { get; init; }
    [JsonRequired] public required Guid[] DeterminationIds { get; init; }
    [JsonRequired] public required Guid[] Adjusts { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashAllocation([property: JsonRequired] Guid DeterminationId, [property: JsonRequired] string Amount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashPaymentCommand : LngCashCommand
{
    [JsonRequired] public required int Slot { get; init; }
    [JsonRequired] public required string Amount { get; init; }
    [JsonRequired] public required LngCashAllocation[] Allocations { get; init; }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LngCashCreditCommand : LngCashCommand
{
    [JsonRequired] public required int Slot { get; init; }
    [JsonRequired] public required Guid PayableId { get; init; }
    [JsonRequired] public required Guid ReceivableId { get; init; }
    [JsonRequired] public required string Amount { get; init; }
}
