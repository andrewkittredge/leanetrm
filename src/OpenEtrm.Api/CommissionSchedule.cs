using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record CommissionRowCommand(Guid OperationId, JsonElement Row);
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record CommissionScheduleRead(FuturesReadRequest? Context);

// D484: a commission schedule row as submitted. The managed terms are checked with the same calculation contract that
// prices executions; the native writer checks them again with authority, overlap, broker and reference visibility.
internal static class CommissionSchedule
{
    static readonly string[] Keys = ["rowId", "expectedRevision", "kind", "brokerId", "brokerRevision", "product", "productCode", "validFrom",
        "validTo", "status", "basis", "rate", "currencyCode", "decimalPlaces", "rounding", "dueRule", "dueParameter"];

    internal static string Submission(JsonElement row, Guid referenceCatalog, Guid referenceRevision)
    {
        if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(Keys.Order(StringComparer.Ordinal)) is false)
            throw Terms();
        try
        {
            string? Text(string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? null : row.GetProperty(name).GetString();
            int? Number(string name) => row.GetProperty(name).ValueKind == JsonValueKind.Null ? null : row.GetProperty(name).GetInt32();
            DateOnly Day(string? value) => DateOnly.ParseExact(value ?? throw Terms(), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var from = Day(Text("validFrom"));
            if (Text("validTo") is { } end && Day(end) <= from) throw Terms();
            if (Text("status") is not ("active" or "withdrawn") || Number("expectedRevision") is null or < 0 ||
                Text("rowId") is { } id && !Guid.TryParse(id, out _) || !Guid.TryParse(Text("brokerId"), out _) || Number("brokerRevision") is null or <= 0)
                throw Terms();
            _ = new CommissionRate(Guid.NewGuid(), 1, Text("kind")!, Text("product")!, Text("basis")!, ExactDecimal.Parse(Text("rate") ?? throw Terms()),
                new ReferenceKey(new(referenceCatalog, referenceRevision), Text("currencyCode") ?? throw Terms()), Number("decimalPlaces") ?? throw Terms(),
                Text("rounding")!, Text("dueRule")!, Number("dueParameter"));
            _ = Text("productCode") ?? throw Terms();
        }
        // Malformed values and unsupported terms are the same refusal; the native writer names nothing more.
        catch (Exception e) when (e is not TermsException and (InvalidOperationException or FormatException or KeyNotFoundException or MarketDataException))
        {
            throw Terms();
        }
        var submitted = JsonNode.Parse(row.GetRawText())!.AsObject();
        // One rate is one fact whatever its written scale.
        submitted["rate"] = ExactDecimal.Parse(row.GetProperty("rate").GetString()!).ToString();
        submitted["referenceCatalogId"] = referenceCatalog;
        submitted["referenceRevisionId"] = referenceRevision;
        return submitted.ToJsonString();
    }

    // The schedule as the bound read's knowledge view knows it. Rows are edited only over working data.
    internal static async Task<object> Directory(Npgsql.NpgsqlConnection connection, PreviewManifest manifest, TradingView view, CancellationToken ct)
    {
        var directory = JsonNode.Parse((await LifecycleNative.Read(connection, "SELECT security.execution_commission_directory($1,$2,$3)::text", ct,
            manifest.CatalogId, manifest.ReferenceCatalogId, manifest.ReferenceRevisionId)).GetRawText())!.AsObject();
        directory["canEdit"] = directory["canManage"]!.GetValue<bool>() && view.Working;
        directory.Remove("canManage");
        return directory;
    }

    internal static string Error(string code) => code switch
    {
        "commission_overlap" => "Another active row for this broker, commission kind and product already covers part of these trade dates.",
        "commission_stale" => "The row changed. Reload its latest revision before saving.",
        "commission_request_conflict" => "This request identity already saved different terms.",
        "commission_determination" => "The commission inputs or result do not match the retained trade and schedule; nothing was recorded.",
        "commission_schedule_ambiguous" => "More than one active commission row covers this trade date.",
        _ => "Select an available broker version, a product and currency of the reference data, and supported commission terms."
    };

    sealed class TermsException() : MarketDataException("commission_terms", Error("commission_terms"));
    static TermsException Terms() => new();
}
