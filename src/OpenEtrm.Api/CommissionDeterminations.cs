using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record CommissionDetermineRequest(FuturesReadRequest Context, Guid TradeId, Guid OperationId);

// D494: the managed determination of a trade's commissions. It reads the retained facts of the trade's current head
// revision and the schedule rows visible to the writer, computes each applicable commission, and hands the results to the
// native writer, which selects the rows and recomputes every amount independently before recording them.
internal static class CommissionDeterminations
{
    internal const string Booking = "booking", Amendment = "amendment", Determination = "determination";

    internal static async Task<JsonElement> Determine(NpgsqlConnection connection, Guid catalog, Guid operation, Guid trade, string origin, CancellationToken ct)
    {
        if (trade == Guid.Empty || operation == Guid.Empty) throw Refused();
        // A retry, an option-event future or a revision without brokers is answered without a managed result.
        await using (var settled = ScheduleStore.Command(connection, "SELECT security.execution_commission_settled($1,$2,$3,$4)::text", catalog, operation, trade, origin))
            if (await settled.ExecuteScalarAsync(ct) is string outcome) return JsonSerializer.Deserialize<JsonElement>(outcome);
        var facts = await LifecycleNative.Read(connection, "SELECT security.execution_commission_inputs($1,$2)::text", ct, catalog, trade);
        if (facts.ValueKind != JsonValueKind.Object) throw Refused();
        var managed = facts.GetProperty("brokersRecorded").GetBoolean() ? await Managed(connection, catalog, facts, ct) : [];
        return await LifecycleNative.Read(connection, "SELECT security.determine_execution_commissions($1,$2,$3,$4,$5::jsonb)::text", ct,
            catalog, operation, trade, origin, JsonSerializer.Serialize(managed));
    }

    // A revision's commissions as the read's knowledge view knows them.
    internal static Task<JsonElement> State(NpgsqlConnection connection, Guid catalog, Guid trade, int revision, CancellationToken ct) =>
        LifecycleNative.Read(connection, "SELECT security.execution_commission_state($1,$2,$3)::text", ct, catalog, trade, revision);

    // A read's state object with its revision's commissions added.
    internal static async Task<JsonNode> WithState(NpgsqlConnection connection, Guid catalog, Guid trade, int revision, object state, CancellationToken ct)
    {
        var node = JsonSerializer.SerializeToNode(state)!.AsObject();
        node["commissions"] = JsonNode.Parse((await State(connection, catalog, trade, revision, ct)).GetProperty("commissions").GetRawText());
        return node;
    }

    static async Task<List<object>> Managed(NpgsqlConnection connection, Guid catalog, JsonElement facts, CancellationToken ct)
    {
        string Text(string name) => facts.GetProperty(name).ValueKind == JsonValueKind.Null ? throw Refused() : facts.Text(name);
        string? Optional(string name) => facts.GetProperty(name).ValueKind == JsonValueKind.Null ? null : facts.Text(name);
        var product = Text("product");
        var referenceCatalog = Guid.Parse(Text("referenceCatalogId"));
        var referenceRevision = Guid.Parse(Text("referenceRevisionId"));
        var productCode = Text("productCode");
        var tradeDate = DateOnly.ParseExact(Text("tradeDate"), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var rows = (await PreviewDatabase.Rows(connection, """
            SELECT row_to_json(r)::text FROM(SELECT id,revision,kind,broker_id,product,reference_catalog_id,reference_revision_id,product_code,valid_from,valid_to,
              status,basis,rate::text AS rate,currency_code,decimal_places,rounding,due_rule,due_parameter
              FROM trading.execution_commission_rows WHERE catalog_id=$1 AND product=$2 AND reference_catalog_id=$3 AND product_code=$4)r
            """, [catalog, product, referenceCatalog, productCode], ct))
            .Select(r => new CommissionScheduleRow(
                new CommissionRate(r.Id("id"), Integer(r, "revision"), r.Text("kind"), r.Text("product"), r.Text("basis"), ExactDecimal.Parse(r.Text("rate")),
                    new ReferenceKey(new(r.Id("reference_catalog_id"), r.Id("reference_revision_id")), r.Text("currency_code")), Integer(r, "decimal_places"),
                    r.Text("rounding"), r.Text("due_rule"), r.OptionalText("due_parameter") is { } parameter ? int.Parse(parameter, CultureInfo.InvariantCulture) : null),
                r.Id("broker_id"), r.Id("reference_catalog_id"), r.Text("product_code"), DateOnly.ParseExact(r.Text("valid_from"), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.OptionalText("valid_to") is { } end ? DateOnly.ParseExact(end, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null, r.Text("status")))
            .ToArray();
        var lots = ExactDecimal.Parse(Text("lots"));
        var managed = new List<object>();
        foreach (var (kind, brokerField) in new[] { (ExecutionCommission.Clearing, "clearingBrokerId"), (ExecutionCommission.Execution, "executingBrokerId") })
        {
            if (Optional(brokerField) is not { } broker) continue;
            var row = ExecutionCommission.Select(rows, kind, Guid.Parse(broker), product, referenceCatalog, productCode, tradeDate);
            // The notional retains the execution's exact currency reference; equal codes in other revisions are not a mapping.
            // A missing lot quantity, multiplier or currency leaves no notional, so a per-notional fee is unassessed.
            var notional = row is not null && Optional("lotQuantity") is { } lotQuantity && Optional("multiplier") is { } multiplier && Optional("currency") is { } currency
                ? new CommissionNotional(ExactDecimal.Parse(lotQuantity), ExactDecimal.Parse(Text("executionPrice")), ExactDecimal.Parse(multiplier),
                    new ReferenceKey(new(referenceCatalog, referenceRevision), currency))
                : null;
            var result = ExecutionCommission.Determine(row, new CommissionExecution(tradeDate, lots, Optional("positionEffect"), notional));
            managed.Add(new
            {
                kind,
                status = result.Status,
                reason = result.Reason,
                rowId = result.Row?.Id,
                rowRevision = result.Row?.Revision,
                exactAmount = result.ExactAmount?.Amount.ToString(),
                amount = result.Amount?.Amount.ToString(),
                paymentDate = result.PaymentDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            });
        }
        return managed;
    }

    static int Integer(JsonElement row, string name) => int.Parse(row.Text(name), CultureInfo.InvariantCulture);
    static MarketDataException Refused() => new("commission_determination", "The trade's retained commission inputs are unavailable.");
}
