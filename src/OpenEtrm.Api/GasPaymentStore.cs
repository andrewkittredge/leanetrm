using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasPaymentReadRequest(FuturesReadRequest Context, Guid TradeId, Guid BindingId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasPaymentAllocation([property: JsonRequired] int Occurrence, string Amount);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasPaymentRecordRequest(FuturesReadRequest Context, Guid OperationId, Guid TradeId, Guid BindingId,
    [property: JsonRequired] int ExpectedRevision, [property: JsonRequired] int Slot, string BusinessKey, string PaidAt, string Currency, string Amount,
    ImmutableArray<GasPaymentAllocation> Allocations);

// Recorded gas payments of one binding through the API (D474). The person recording a payment states its allocation to
// the binding's occurrences; the database records it as a fact and replays a known operation to its first outcome.
public sealed class GasPaymentStore(PreviewDatabase database)
{
    static MarketDataException Error(string code, string message) => new(code, message);
    // The row reader keeps numbers as their exact text.
    static int Int(JsonElement row, string name) => int.Parse(row.Text(name), CultureInfo.InvariantCulture);
    internal static string? Message(string code) => code switch
    {
        "gas_payment_input" => "Supply the payment's key, paid instant, currency, amount and its allocation to distinct occurrences.",
        "gas_payment_conflict" => "This operation already recorded another payment, or the trade changed. Refresh and review the payment.",
        "gas_payment_binding" => "Name one of the trade's current bindings.",
        "gas_payment_trade" => "This trade is not visible in the selected view.",
        "gas_payment_later" => "The payment was made after the working As of. Record it at a working As of at or after its paid instant.",
        "gas_payment_slot" => "Choose a payment slot of this binding.",
        "gas_payment_currency" => "Record the payment in its slot's currency.",
        "gas_payment_amount" => "The amount must use the currency's minor units, carry the payment's direction and equal the sum of its allocations.",
        "gas_payment_occurrence" => "Allocate only to occurrences of this binding whose first gas day has ended by the paid instant.",
        "gas_payment_limit" => "This trade has reached the supported number of recorded payments.",
        _ => null
    };

    // The binding's payment occurrences, with what its recorded payments allocate to each, and those payments: the
    // latest known revision of each business key. What is still owed is the valuation's; this read needs no market data.
    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, GasPaymentReadRequest body, bool working, CancellationToken ct)
    {
        var data = await LifecycleNative.Read(c, "SELECT security.read_gas_payment_occurrences($1,$2,$3,$4,$5)::text", ct,
            database.Manifest.CatalogId, body.TradeId, body.BindingId, frame.ContextId ?? throw Error("gas_payment_context", "Retain the certified payment context."), frame.At);
        var payments = await PreviewDatabase.Rows(c, $"""
            SELECT json_build_object('paymentId',p.id,'slot',p.slot,'businessKey',p.business_key,'revision',p.revision,'paidAt',p.paid_at,
             'currency',p.currency_code,'amount',trim_scale(p.amount)::text,'allocations',(SELECT json_agg(json_build_object('occurrence',a.occurrence,'amount',trim_scale(a.amount)::text) ORDER BY a.occurrence)
              FROM trading.gas_cash_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(p.catalog_id,p.id)))::text
            FROM({GasCashPaymentStore.LatestPayments})p ORDER BY p.slot,p.paid_at,p.business_key
            """, [database.Manifest.CatalogId, body.TradeId, body.BindingId], ct);
        // What the binding's recorded payments allocate to each occurrence, summed exactly.
        var paid = (await PreviewDatabase.Rows(c, $"SELECT json_build_object('slot',p.slot,'occurrence',a.occurrence,'amount',trim_scale(sum(a.amount))::text)::text FROM({GasCashPaymentStore.LatestPayments})p " +
            "JOIN trading.gas_cash_payment_allocations a ON(a.catalog_id,a.payment_id)=(p.catalog_id,p.id) GROUP BY p.slot,a.occurrence", [database.Manifest.CatalogId, body.TradeId, body.BindingId], ct))
            .ToDictionary(r => (Int(r, "slot"), Int(r, "occurrence")), r => r.Text("amount"));
        return new
        {
            body.TradeId, body.BindingId, expectedRevision = Int(data, "revision"), bindings = Int(data, "bindings"),
            coverageFrom = data.OptionalText("coverageFrom"), coverageTo = data.OptionalText("coverageTo"),
            occurrences = data.GetProperty("occurrences").EnumerateArray().Select(o => new
            {
                slot = Int(o, "slot"), code = o.Text("code"), role = o.Text("role"), occurrence = Int(o, "occurrence"),
                deliveryFrom = o.Text("delivery_from"), deliveryTo = o.Text("delivery_to"), paymentAt = o.GetProperty("payment_at"),
                currency = o.Text("currency"), minorUnits = Int(o, "minor_units"),
                recorded = paid.GetValueOrDefault((Int(o, "slot"), Int(o, "occurrence")))
            }),
            payments = payments.Select(p => new
            {
                paymentId = p.Id("paymentId"), slot = Int(p, "slot"), businessKey = p.Text("businessKey"), revision = Int(p, "revision"), paidAt = p.GetProperty("paidAt"),
                currency = p.Text("currency"), amount = p.Text("amount"),
                allocations = p.GetProperty("allocations").EnumerateArray().Select(a => new { occurrence = Int(a, "occurrence"), amount = a.Text("amount") })
            }),
            canWrite = await new GasDailyQuantities(database).RecordRefusal(c, working, ct) is null
        };
    }

    // The payload the database operation receives: exactly its own members.
    static string Payload(GasPaymentRecordRequest body) => new JsonObject
    {
        ["operationId"] = body.OperationId.ToString(), ["tradeId"] = body.TradeId.ToString(), ["bindingId"] = body.BindingId.ToString(),
        ["expectedRevision"] = body.ExpectedRevision, ["slot"] = body.Slot, ["businessKey"] = body.BusinessKey, ["paidAt"] = body.PaidAt,
        ["currency"] = body.Currency, ["amount"] = body.Amount,
        ["allocations"] = new JsonArray([.. (body.Allocations.IsDefault ? [] : body.Allocations).Select(a => (JsonNode)new JsonObject { ["occurrence"] = a.Occurrence, ["amount"] = a.Amount })])
    }.ToJsonString();

    public async Task<JsonElement> Record(NpgsqlConnection c, InputFrame frame, GasPaymentRecordRequest body, CancellationToken ct)
    {
        if (body.Context is not { Convention: PhysicalGasStore.Convention, KnowledgeMode: "current", ContextId: null })
            throw Error("historical_read_only", "Return to working data before recording a payment.");
        if (body.OperationId == Guid.Empty || body.Allocations.IsDefaultOrEmpty)
            throw Error("gas_payment_input", "Supply the operation, the payment and its allocation to the binding's occurrences.");
        // A payment is recorded at the working As of, which its paid instant cannot follow.
        if (DateTimeOffset.TryParse(body.PaidAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var paidAt) && paidAt > frame.At)
            throw Error("gas_payment_later", Message("gas_payment_later")!);
        var payload = Payload(body);
        // A retried command receives its first outcome, even after a later revision of the same payment.
        await using (var retry = ScheduleStore.Command(c, "SELECT security.gas_payment_status($1,$2,$3::jsonb)::text", database.Manifest.CatalogId, body.OperationId, payload))
            if (await retry.ExecuteScalarAsync(ct) is string prior) return JsonSerializer.Deserialize<JsonElement>(prior);
        await using var q = ScheduleStore.Command(c, "SELECT security.record_gas_cash_payment($1,$2::jsonb,$3)::text", database.Manifest.CatalogId, payload, frame.At);
        var result = JsonSerializer.Deserialize<JsonElement>((string)(await q.ExecuteScalarAsync(ct))!);
        return JsonSerializer.SerializeToElement(new
        {
            operationId = result.Id("operationId"), tradeId = result.Id("tradeId"), bindingId = body.BindingId, paymentId = result.Id("paymentId"),
            revision = int.Parse(result.Text("revision"), CultureInfo.InvariantCulture), previousId = result.OptionalId("previousId")
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    public async Task<object> Status(NpgsqlConnection c, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw Error("gas_payment_input", "Supply the retained operation identity.");
        await using var command = ScheduleStore.Command(c, "SELECT security.gas_payment_status($1,$2,NULL)::text", database.Manifest.CatalogId, operation);
        return await command.ExecuteScalarAsync(ct) is string value ? JsonSerializer.Deserialize<JsonElement>(value) : new { found = false };
    }
}
