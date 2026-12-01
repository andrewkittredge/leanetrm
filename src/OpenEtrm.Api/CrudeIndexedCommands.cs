using System.Text.Json.Serialization;
namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public abstract record CrudeIndexedCommand : ReviewedCashCommand;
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
public sealed record CrudeIndexedAllocation([property: JsonRequired] Guid DeterminationId, [property: JsonRequired] string Amount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedPaymentCommand : CrudeIndexedCommand
{
    [JsonRequired] public required string Amount { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Guid? DeterminationId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public CrudeIndexedAllocation[]? Allocations { get; init; }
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
