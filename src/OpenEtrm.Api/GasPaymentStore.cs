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
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasPaymentSplitRequest(FuturesReadRequest Context, Guid TradeId, Guid BindingId, [property: JsonRequired] int ExpectedRevision,
    [property: JsonRequired] int Slot, string Amount, ImmutableArray<int> Occurrences);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasPaymentReviewRequest(FuturesReadRequest Context, Guid TradeId, Guid BindingId, [property: JsonRequired] int ExpectedRevision,
    [property: JsonRequired] int Slot, string Amount,
    ImmutableArray<GasPaymentAllocation> Allocations);

// Recorded gas payments of one binding through the API (D476). The person recording a payment states its allocation to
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
        "gas_payment_split" => "State an exact amount in the currency and choose occurrences this binding holds gas days of; every occurrence must receive part of it.",
        _ => null
    };

    // The binding's payment occurrences, with the gas days it holds of each and what its recorded payments allocate to each,
    // and those payments: the latest known revision of each business key. Each occurrence also carries, from every other
    // binding, that binding's occurrences of the same payment over overlapping retained gas days, with the days that binding
    // holds of each, its currency and its allocations (D489). What is still owed is the valuation's; this read needs no
    // market data.
    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, GasPaymentReadRequest body, bool working, CancellationToken ct)
    {
        var data = await Crossing(c, frame, body.TradeId, body.BindingId, others: true, ct);
        var payments = await PreviewDatabase.Rows(c, $"""
            SELECT json_build_object('paymentId',p.id,'slot',p.slot,'businessKey',p.business_key,'revision',p.revision,'paidAt',p.paid_at,
             'currency',p.currency_code,'amount',trim_scale(p.amount)::text,'allocations',(SELECT json_agg(json_build_object('occurrence',a.occurrence,'amount',trim_scale(a.amount)::text) ORDER BY a.occurrence)
              FROM trading.gas_cash_payment_allocations a WHERE(a.catalog_id,a.payment_id)=(p.catalog_id,p.id)))::text
            FROM({GasCashPaymentStore.LatestPayments})p ORDER BY p.slot,p.paid_at,p.business_key
            """, [database.Manifest.CatalogId, body.TradeId, body.BindingId], ct);
        var paid = new Dictionary<Guid, Dictionary<(int, int), string>> { [body.BindingId] = await Paid(c, body.TradeId, body.BindingId, ct) };
        foreach (var other in data.GetProperty("occurrences").EnumerateArray().SelectMany(o => o.GetProperty("crossing").EnumerateArray()).Select(x => x.Id("binding")).Distinct())
            paid[other] = await Paid(c, body.TradeId, other, ct);
        string? Recorded(Guid binding, JsonElement o) => paid[binding].GetValueOrDefault((Int(o, "slot"), Int(o, "occurrence")));
        return new
        {
            body.TradeId,
            body.BindingId,
            expectedRevision = Int(data, "revision"),
            bindings = Int(data, "bindings"),
            coverageFrom = data.OptionalText("coverageFrom"),
            coverageTo = data.OptionalText("coverageTo"),
            occurrences = data.GetProperty("occurrences").EnumerateArray().Select(o => new
            {
                slot = Int(o, "slot"),
                code = o.Text("code"),
                role = o.Text("role"),
                occurrence = Int(o, "occurrence"),
                deliveryFrom = o.Text("delivery_from"),
                deliveryTo = o.Text("delivery_to"),
                paymentAt = o.GetProperty("payment_at"),
                currency = o.Text("currency"),
                minorUnits = Int(o, "minor_units"),
                recorded = Recorded(body.BindingId, o),
                heldFrom = o.Text("held_from"),
                heldTo = o.Text("held_to"),
                heldDays = Int(o, "held_days"),
                crossing = o.GetProperty("crossing").EnumerateArray().Select(x => new
                {
                    bindingId = x.Id("binding"),
                    coverageFrom = x.OptionalText("coverage_from"),
                    coverageTo = x.OptionalText("coverage_to"),
                    slot = Int(x, "slot"),
                    occurrence = Int(x, "occurrence"),
                    deliveryFrom = x.Text("delivery_from"),
                    deliveryTo = x.Text("delivery_to"),
                    heldFrom = x.Text("held_from"),
                    heldTo = x.Text("held_to"),
                    heldDays = Int(x, "held_days"),
                    currency = x.Text("currency"),
                    minorUnits = Int(x, "minor_units"),
                    recorded = Recorded(x.Id("binding"), x)
                })
            }),
            payments = payments.Select(p => new
            {
                paymentId = p.Id("paymentId"),
                slot = Int(p, "slot"),
                businessKey = p.Text("businessKey"),
                revision = Int(p, "revision"),
                paidAt = p.GetProperty("paidAt"),
                currency = p.Text("currency"),
                amount = p.Text("amount"),
                allocations = p.GetProperty("allocations").EnumerateArray().Select(a => new { occurrence = Int(a, "occurrence"), amount = a.Text("amount") })
            }),
            canWrite = await new GasDailyQuantities(database).RecordRefusal(c, working, ct) is null
        };
    }

    Task<JsonElement> Crossing(NpgsqlConnection c, InputFrame frame, Guid trade, Guid binding, bool others, CancellationToken ct) =>
        LifecycleNative.Read(c, "SELECT security.read_gas_payment_crossing($1,$2,$3,$4,$5,$6)::text", ct,
            database.Manifest.CatalogId, trade, binding, frame.ContextId ?? throw Error("gas_payment_context", "Retain the certified payment context."), frame.At, others);

    // What a binding's recorded payments allocate to each of its occurrences, summed exactly.
    async Task<Dictionary<(int, int), string>> Paid(NpgsqlConnection c, Guid trade, Guid binding, CancellationToken ct) =>
        (await PreviewDatabase.Rows(c, $"SELECT json_build_object('slot',p.slot,'occurrence',a.occurrence,'amount',trim_scale(sum(a.amount))::text)::text FROM({GasCashPaymentStore.LatestPayments})p " +
            "JOIN trading.gas_cash_payment_allocations a ON(a.catalog_id,a.payment_id)=(p.catalog_id,p.id) GROUP BY p.slot,a.occurrence", [database.Manifest.CatalogId, trade, binding], ct))
            .ToDictionary(r => (Int(r, "slot"), Int(r, "occurrence")), r => r.Text("amount"));

    // The payment slot's occurrences of this binding alone, under the head revision the request was reviewed against: a
    // changed head refuses as recording does.
    async Task<JsonElement[]> SlotOccurrences(NpgsqlConnection c, InputFrame frame, Guid trade, Guid binding, int revision, int slot, CancellationToken ct)
    {
        var read = await Crossing(c, frame, trade, binding, others: false, ct);
        if (Int(read, "revision") != revision) throw Error("gas_payment_conflict", Message("gas_payment_conflict")!);
        var occurrences = read.GetProperty("occurrences").EnumerateArray().Where(o => Int(o, "slot") == slot).ToArray();
        return occurrences.Length == 0 ? throw Error("gas_payment_slot", Message("gas_payment_slot")!) : occurrences;
    }

    static MarketDataException Unknown() => Error("gas_payment_occurrence", "Choose distinct occurrences of this binding's payment.");

    // A suggested allocation of an amount to the chosen occurrences, in proportion to the gas days this binding holds of
    // each. It records nothing: the allocation recorded is the one the person states and reviews.
    public async Task<object> Split(NpgsqlConnection c, InputFrame frame, GasPaymentSplitRequest body, CancellationToken ct)
    {
        var occurrences = await SlotOccurrences(c, frame, body.TradeId, body.BindingId, body.ExpectedRevision, body.Slot, ct);
        var chosen = body.Occurrences.IsDefault ? [] : body.Occurrences;
        // No chosen occurrence has no split; an occurrence the binding does not have is named.
        if (chosen.Distinct().Count() != chosen.Length || chosen.Any(n => !occurrences.Any(o => Int(o, "occurrence") == n))) throw Unknown();
        var held = chosen.Select(n => Int(occurrences.First(o => Int(o, "occurrence") == n), "held_days")).ToArray();
        var split = SplitByDays(body.Amount ?? "", Int(occurrences[0], "minor_units"), held) ?? throw Error("gas_payment_split", Message("gas_payment_split")!);
        return new { allocations = chosen.Select((n, i) => new { occurrence = n, amount = split[i] }) };
    }

    // The stated allocation's exact total against the amount, before anything is recorded.
    public async Task<object> Review(NpgsqlConnection c, InputFrame frame, GasPaymentReviewRequest body, CancellationToken ct)
    {
        var occurrences = await SlotOccurrences(c, frame, body.TradeId, body.BindingId, body.ExpectedRevision, body.Slot, ct);
        var allocations = body.Allocations.IsDefault ? [] : body.Allocations;
        if (allocations.IsEmpty) throw Error("gas_payment_input", "State the amount at least one occurrence receives.");
        if (allocations.Select(a => a.Occurrence).Distinct().Count() != allocations.Length ||
            allocations.Any(a => !occurrences.Any(o => Int(o, "occurrence") == a.Occurrence))) throw Unknown();
        var places = Int(occurrences[0], "minor_units");
        var amount = Allocated([body.Amount ?? ""], places);
        var allocated = Allocated([.. allocations.Select(a => a.Amount ?? "")], places);
        if (amount is null || allocated is null) throw Error("gas_payment_amount", Message("gas_payment_amount")!);
        return new { currency = occurrences[0].Text("currency"), amount, allocated, balanced = amount == allocated };
    }

    // An exact decimal as whole minor units of a currency with the given places, or null when it is not one.
    static System.Numerics.BigInteger? Minor(string text, int places)
    {
        var m = System.Text.RegularExpressions.Regex.Match(text, @"^(-?)([0-9]{1,24})(?:[.]([0-9]{1,18}))?\z");
        if (!m.Success || m.Groups[3].Value.Length > places) return null;
        var units = System.Numerics.BigInteger.Parse(m.Groups[2].Value + m.Groups[3].Value.PadRight(places, '0'), CultureInfo.InvariantCulture);
        return m.Groups[1].Value == "-" ? -units : units;
    }

    static string Decimal(System.Numerics.BigInteger units, int places)
    {
        var digits = System.Numerics.BigInteger.Abs(units).ToString(CultureInfo.InvariantCulture).PadLeft(places + 1, '0');
        var text = places == 0 ? digits : (digits[..^places] + "." + digits[^places..]).TrimEnd('0').TrimEnd('.');
        return (units.Sign < 0 ? "-" : "") + text;
    }

    // In proportion to the held days, in whole minor units, the remainder on the last; null when the amount is not exact
    // in the currency, no occurrence or one without held days is chosen, or an occurrence would receive nothing, which
    // cannot be recorded.
    internal static IReadOnlyList<string>? SplitByDays(string amount, int places, IReadOnlyList<int> heldDays)
    {
        if (Minor(amount, places) is not { } total || heldDays.Count == 0 || heldDays.Any(d => d <= 0)) return null;
        var weight = heldDays.Sum(d => (long)d);
        var left = total;
        var shares = heldDays.Select((d, i) => { var share = i == heldDays.Count - 1 ? left : total * d / weight; left -= share; return share; }).ToArray();
        return shares.Any(s => s.IsZero) ? null : [.. shares.Select(s => Decimal(s, places))];
    }

    // The exact sum of amounts in the currency's minor units, or null when one is not exact in it.
    internal static string? Allocated(IReadOnlyList<string> amounts, int places)
    {
        var units = amounts.Select(a => Minor(a, places)).ToArray();
        return units.Any(u => u is null) ? null : Decimal(units.Aggregate(System.Numerics.BigInteger.Zero, (sum, u) => sum + u!.Value), places);
    }

    // The payload the database operation receives: exactly its own members.
    static string Payload(GasPaymentRecordRequest body) => new JsonObject
    {
        ["operationId"] = body.OperationId.ToString(),
        ["tradeId"] = body.TradeId.ToString(),
        ["bindingId"] = body.BindingId.ToString(),
        ["expectedRevision"] = body.ExpectedRevision,
        ["slot"] = body.Slot,
        ["businessKey"] = body.BusinessKey,
        ["paidAt"] = body.PaidAt,
        ["currency"] = body.Currency,
        ["amount"] = body.Amount,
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
            operationId = result.Id("operationId"),
            tradeId = result.Id("tradeId"),
            bindingId = body.BindingId,
            paymentId = result.Id("paymentId"),
            revision = int.Parse(result.Text("revision"), CultureInfo.InvariantCulture),
            previousId = result.OptionalId("previousId")
        }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    public async Task<object> Status(NpgsqlConnection c, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw Error("gas_payment_input", "Supply the retained operation identity.");
        await using var command = ScheduleStore.Command(c, "SELECT security.gas_payment_status($1,$2,NULL)::text", database.Manifest.CatalogId, operation);
        return await command.ExecuteScalarAsync(ct) is string value ? JsonSerializer.Deserialize<JsonElement>(value) : new { found = false };
    }
}
