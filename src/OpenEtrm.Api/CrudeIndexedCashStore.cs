using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Crude;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CrudeIndexedReadRequest(FacilityQuantityContext Context, Guid TradeId);

// Operating reads use a business date and certified knowledge cutoff. They do
// not require a post-delivery valuation or an unrelated market close.
public sealed class CrudeIndexedCashStore(PreviewDatabase database)
{
    private Guid Catalog => database.Manifest.CatalogId;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string Text(JsonElement row, string key) => row.GetProperty(key).ValueKind == JsonValueKind.String ? row.Text(key) : row.GetProperty(key).GetRawText();
    private static ExactDecimal Number(JsonElement row, string key) => ExactDecimal.Parse(Text(row, key));
    private static int Int(JsonElement row, string key) => int.Parse(Text(row, key), System.Globalization.CultureInfo.InvariantCulture);
    private static DateTimeOffset At(JsonElement row, string key) => CrudeLifecycleStore.Time(row, key);
    private static ImmutableArray<JsonElement> Rows(JsonElement row, string key) => [.. row.GetProperty(key).EnumerateArray()];
    private static string Ratio(JsonElement row, string n, string d) => Text(row, n) + "/" + Text(row, d);
    private static MarketDataException Invalid() => new("crude_indexed_history", "The retained native facts and managed calculation must agree exactly.");

    private Task<(ScheduleContext Context, DateTimeOffset At, bool Working)> Scope(NpgsqlConnection c, FacilityQuantityContext request, ScheduleContext? selected, CancellationToken ct)
        => new OperationalBusinessContext(database).Admit(c, request, selected, "crude_indexed_context", ct);
    private Task<T> Bound<T>(NpgsqlConnection c, (ScheduleContext Context, DateTimeOffset At, bool Working) scope, Func<Task<T>> read, CancellationToken ct)
        => new OperationalBusinessContext(database).ReadBound(c, scope, read, ct);
    private Task<JsonElement> Native(NpgsqlConnection c, Guid trade, CancellationToken ct) =>
        LifecycleNative.Read(c, "SELECT security.read_crude_indexed_cash($1,$2)::text", ct, Catalog, trade);

    internal sealed record Inputs(CrudeIndexedCashTerms Terms, CrudeReceiptTerms Physical, ImmutableArray<CrudeAcceptedReceipt> Receipts,
        ImmutableArray<CrudeIndexedDetermination> Determinations, ImmutableArray<CrudeIndexedCashEvent> Events);
    internal static async Task<Inputs> Parse(NpgsqlConnection c, JsonElement state, CancellationToken ct)
    {
        var h = state.GetProperty("head"); var a = state.GetProperty("assessment");
        var revision = new ReferenceRevision(h.Id("reference_catalog_id"), h.Id("reference_revision_id"));
        ReferenceKey R(string field) => new(revision, h.Text(field));
        var unit = new PriceUnit(R("currency_code"), R("quantity_code"), Number(h, "quote_multiplier"));
        var terms = new CrudeIndexedCashTerms(h.Id("trade_id"), h.Id("instrument_id"), 1, new(Number(h, "quantity"), unit.Quantity), unit,
            Number(h, "consideration_direction"), Int(h, "decimal_places"), ExactUnitPrice.Parse(Text(a, "provisional_price"), unit), At(a, "provisional_due_at"), At(a, "final_due_at"));
        var delivery = state.GetProperty("delivery");
        var deliveryRevision = new ReferenceRevision(delivery.Id("delivery_catalog_id"), delivery.Id("delivery_revision_id"));
        ReferenceKey D(string field) => new(deliveryRevision, delivery.Text(field));
        CrudeQuantityEquivalence? equivalence = null;
        if (delivery.OptionalId("setup_id") is not null)
        {
            var deliveryUnits = await UnitOperations.ReadConverter(c, deliveryRevision, ct);
            var pricingUnits = await UnitOperations.ReadConverter(c, revision, ct);
            equivalence = new(deliveryUnits.Specification(D("quantity_code")), pricingUnits.Specification(unit.Quantity),
                [.. Rows(delivery, "delivery_dimensions").Select(v => v.GetInt32())], [.. Rows(delivery, "pricing_dimensions").Select(v => v.GetInt32())],
                delivery.Text("quantity_policy"), deliveryUnits, pricingUnits);
        }
        var physical = new CrudeReceiptTerms(terms.TradeId, h.Id("legal_entity_id"), new(D("facility_code"), D("custody_point_code")), D("grade_code"), terms.ContractQuantity, new(At(h, "delivery_from"), At(h, "delivery_to"))) { QuantityEquivalence = equivalence };
        var all = Rows(state, "receipts");
        var heads = all.Where(r => !all.Any(l => l.OptionalId("previous_id") == r.Id("id"))).ToImmutableArray();
        if (heads.Any(r => r.Text("disposition") != "owned_inventory" || !r.GetProperty("title_transferred").GetBoolean()) ||
            Rows(state, "allocations").Length != 0 || Rows(state, "dispatches").Length != 0) throw Invalid();
        var receipts = heads.Select(r => new CrudeAcceptedReceipt(r.Id("id"), At(r, "effective_at"), new(Number(r, "quantity"), unit.Quantity), physical.Grade, physical.Location, CrudeReceiptTitle.Transferred)).ToImmutableArray();
        var determinations = Rows(state, "determinations").Select(d =>
        {
            var receipt = all.Single(r => r.Id("id") == d.Id("receipt_id")); var price = d.GetProperty("price");
            if (!heads.Any(r => r.Id("id") == receipt.Id("id"))) throw Invalid();
            return new CrudeIndexedDetermination(d.Id("id"), terms, new(receipt.Id("id"), Int(receipt, "revision"), new(Number(receipt, "quantity"), unit.Quantity), At(receipt, "effective_at")),
                (CrudeDeterminationStage)Int(d, "stage"), ExactUnitPrice.Parse(Ratio(price, "numerator", "denominator"), unit), price.Id("id"), At(d, "effective_at"), At(d, "due_at"), Int(d, "ordinal"),
                d.OptionalId("previous_receipt_id"), d.OptionalId("previous_total_id"), ExactMoney.Parse(Ratio(d, "entitlement_numerator", "entitlement_denominator"), unit.Currency),
                ExactMoney.Parse(Ratio(d, "total_numerator", "total_denominator"), unit.Currency), new(Number(d, "rounded_total"), unit.Currency), new(Number(d, "contribution"), unit.Currency));
        }).ToImmutableArray();
        var ordered = Rows(state, "documents").Select(d => (Kind: "document", Row: d)).Concat(Rows(state, "cashPayments").Select(d => (Kind: "payment", Row: d)))
            .Concat(Rows(state, "creditApplications").Select(d => (Kind: "credit_application", Row: d))).OrderBy(d => Int(d.Row, "version")).ToArray();
        var events = ordered.Select((entry, n) =>
        {
            var r = entry.Row; var id = r.Id("id"); var at = At(r, "effective_at");
            return entry.Kind switch
            {
                "document" => (CrudeIndexedCashEvent)new CrudeIndexedDocument(id, n + 1, at, [.. Rows(r, "determinations").Select(x => x.GetGuid())], [.. Rows(r, "adjusts").Select(x => x.GetGuid())]),
                "payment" => Payment(r, id, n + 1, at, unit.Currency, "determination_id"),
                _ => new CrudeIndexedCreditApplication(id, n + 1, at, r.Id("payable_id"), r.Id("receivable_id"), new(Number(r, "amount"), unit.Currency))
            };
        }).ToImmutableArray();
        return new(terms, physical, receipts, determinations, events);
    }
    private static CrudeIndexedCashEvent Payment(JsonElement row, Guid id, int ordinal, DateTimeOffset at, ReferenceKey currency, string target)
        => row.TryGetProperty("allocations", out var allocations)
            ? new CrudeIndexedAllocatedPayment(id, ordinal, at, new(Number(row, "amount"), currency),
                [.. allocations.EnumerateArray().Select(a => new CrudeIndexedPaymentAllocation(a.Id("determinationId"), new(Number(a, "amount"), currency)))])
            : new CrudeIndexedPayment(id, ordinal, at, row.Id(target), new(Number(row, "amount"), currency));
    public async Task<object> Read(NpgsqlConnection c, CrudeIndexedReadRequest request, ScheduleContext? selected, CancellationToken ct)
    {
        var scope = await Scope(c, request.Context, selected, ct);
        return await Bound(c, scope, async () =>
        {
            var state = await Native(c, request.TradeId, ct); var inputs = await Parse(c, state, ct);
            return await Project(c, state, inputs, scope, ct);
        }, ct);
    }
    // Both operating screens project the same authorized native facts at the
    // resolved business/knowledge coordinates. Presentation owns no cash math.
    internal static async Task<object> Project(NpgsqlConnection c, JsonElement state, Inputs inputs, (ScheduleContext Context, DateTimeOffset At, bool Working) scope, CancellationToken ct)
    {
        var head = state.GetProperty("head");
        var labels = await PreviewDatabase.Rows(c, """
            SELECT row_to_json(x)::text FROM(
             SELECT u.symbol quantity_unit,cu.display_code currency FROM ref_data.quantity_specifications q
             JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(q.catalog_id,q.revision_id,q.unit_code)
             JOIN ref_data.currencies cu ON(cu.catalog_id,cu.revision_id,cu.code)=(q.catalog_id,q.revision_id,$4)
             WHERE(q.catalog_id,q.revision_id,q.code)=($1,$2,$3))x
            """, [head.Id("reference_catalog_id"), head.Id("reference_revision_id"), head.Text("quantity_code"), head.Text("currency_code")], ct);
        if (labels.Length != 1) throw Invalid();
        var physical = CrudeReceiptQuantities.Assess(inputs.Physical, inputs.Receipts, scope.At);
        var cash = CrudeIndexedCash.Reconcile(inputs.Terms, inputs.Determinations, inputs.Events, scope.At);
        var fee = Fees(state, inputs, scope.At);
        return new
        {
            context = scope.Context,
            at = scope.At,
            historical = !scope.Working,
            state = Presentation(state),
            display = new { quantityUnit = labels[0].Text("quantity_unit"), currency = labels[0].Text("currency") },
            physical = new { accepted = physical.Accepted.Amount.ToString(), remaining = physical.Remaining.Amount.ToString(), owned = physical.Accepted.Amount.ToString() },
            cash = View(cash, inputs.Terms),
            fee = fee is null ? null : new
            {
                invoiced = fee.Cash.Invoiced.Amount.ToString(),
                paid = fee.Cash.Paid.Amount.ToString(),
                uninvoiced = fee.Cash.Uninvoiced.Amount.ToString(),
                invoices = fee.Invoices.Select(i => new { i.InvoiceId, amount = i.Amount.Amount.ToString(), paid = i.Paid.Amount.ToString(), open = i.Open.Amount.ToString(), i.DueAt })
            }
        };
    }
    // Decimal quantities and rational price components must not pass through a
    // JavaScript Number. Versions/ordinals remain integers for command identity.
    private static JsonNode? Presentation(JsonElement value, string? field = null) => value.ValueKind switch
    {
        JsonValueKind.Object => new JsonObject(value.EnumerateObject().Select(p => new KeyValuePair<string, JsonNode?>(p.Name, Presentation(p.Value, p.Name)))),
        JsonValueKind.Array => new JsonArray(value.EnumerateArray().Select(v => Presentation(v)).ToArray()),
        JsonValueKind.Number when field is "quantity" or "quote_multiplier" or "provisional_price" or "differential" or "amount" or "numerator" or "denominator" or "contribution" or "rounded_total" or "entitlement_numerator" or "entitlement_denominator" or "total_numerator" or "total_denominator" => JsonValue.Create(value.GetRawText()),
        _ => JsonNode.Parse(value.GetRawText())
    };
    private static object View(CrudeIndexedCashState value, CrudeIndexedCashTerms terms) => new
    {
        currency = terms.Unit.Currency.Code,
        decimalPlaces = terms.DecimalPlaces,
        payable = value.Payable.Amount.ToString(),
        receivable = value.Receivable.Amount.ToString(),
        paid = value.Paid.Amount.ToString(),
        unissuedPayable = value.UnissuedPayable.Amount.ToString(),
        unissuedReceivable = value.UnissuedReceivable.Amount.ToString(),
        balances = value.Balances.Select(b => new { b.DeterminationId, b.DocumentId, amount = b.Amount.Amount.ToString(), paid = b.Paid.Amount.ToString(), applied = b.Applied.Amount.ToString(), open = b.Open.Amount.ToString(), b.DueAt })
    };
    private static FacilityQuantityContext Context(JsonElement body) => body.GetProperty("context").Deserialize<FacilityQuantityContext>(Json) ?? throw Invalid();
    private async Task<JsonElement> Prepare(NpgsqlConnection c, (ScheduleContext Context, DateTimeOffset At, bool Working) scope, JsonElement body, string kind, CancellationToken ct, bool capturedWorkingPreview = false)
    {
        if (!scope.Working)
        {
            if (!capturedWorkingPreview) throw new MarketDataException("historical_read_only", "Return to working data to review a new cash operation.");
            // A working assistant question retains its certified cutoff. Native
            // admission still verifies every current fact against that exact cut;
            // this read-only preview cannot advance knowledge or write a fact.
            var request = JsonNode.Parse(body.GetRawText())!.AsObject();
            request["context"] = JsonSerializer.SerializeToNode(new FacilityQuantityContext(scope.Context.EffectiveOn ?? throw Invalid(), "current", null, OperationalBusinessContext.Convention), Json);
            body = JsonSerializer.SerializeToElement(request, Json);
        }
        var preview = await LifecycleNative.Read(c, "SELECT security.preview_crude_indexed_cash($1,$2,$3::jsonb,$4,$5)::text", ct, Catalog, kind, body.GetRawText(), scope.At, scope.Context.ContextId!.Value);
        var state = await Native(c, body.Id("tradeId"), ct); await Verify(c, state, preview.GetProperty("calculation"), scope.At, ct);
        return preview;
    }
    public async Task<JsonElement> Preview(NpgsqlConnection c, JsonElement body, string kind, ScheduleContext? selected, CancellationToken ct)
    {
        var scope = await Scope(c, Context(body), selected, ct);
        return await Bound(c, scope, () => Prepare(c, scope, body, kind, ct, database.AssistantRequest?.Invoke()?.CapturedWorkingRead == true), ct);
    }
    public async Task<JsonElement> Save(NpgsqlConnection c, JsonElement body, string kind, CancellationToken ct, Action? validate = null)
    {
        var old = await LifecycleNative.Read(c, "SELECT security.crude_lifecycle_status($1,$2,$3::jsonb||jsonb_build_object('commandKind',$4::text))::text", ct,
            Catalog, body.Id("operationId"), body.GetRawText(), "indexed_" + kind);
        if (old.TryGetProperty("eventId", out _)) return old;
        validate?.Invoke();
        var scope = await Scope(c, Context(body), null, ct);
        _ = await Bound(c, scope, () => Prepare(c, scope, body, kind, ct), ct);
        return await LifecycleNative.Read(c, "SELECT security.record_crude_indexed_cash($1,$2,$3::jsonb,$4,$5)::text", ct, Catalog, kind, body.GetRawText(), scope.At, scope.Context.ContextId!.Value);
    }
    private static async Task Verify(NpgsqlConnection c, JsonElement state, JsonElement calculation, DateTimeOffset asOf, CancellationToken ct)
    {
        var input = await Parse(c, state, ct); _ = CrudeReceiptQuantities.Assess(input.Physical, input.Receipts, asOf);
        _ = CrudeIndexedCash.Reconcile(input.Terms, input.Determinations, input.Events, asOf);
        _ = Fees(state, input, asOf);
        if (calculation.GetProperty("unchanged").GetBoolean()) return;
        var data = calculation.GetProperty("data"); var id = calculation.Id("id"); var at = At(calculation, "effectiveAt");
        var kind = calculation.Text("kind");
        if (kind is "fee_invoice" or "fee_payment") { _ = Fees(state, input, asOf, calculation); return; }
        if (kind == "receipt")
        {
            var prior = calculation.OptionalId("previousEventId");
            var receipts = input.Receipts.Where(r => r.Id != prior).Append(new(id, at, new(Number(data, "quantity"), input.Terms.Unit.Quantity), input.Physical.Grade, input.Physical.Location, CrudeReceiptTitle.Transferred)).ToImmutableArray();
            _ = CrudeReceiptQuantities.Assess(input.Physical, receipts, asOf); return;
        }
        if (kind == "determination")
        {
            var r = Rows(state, "receipts").Single(r => r.Id("id") == data.Id("receiptId"));
            var price = data.GetProperty("price"); var exactPrice = ExactUnitPrice.Parse(Ratio(price, "numerator", "denominator"), input.Terms.Unit);
            if (Int(data, "stage") == 2)
            {
                var values = Rows(price, "observations");
                var actual = values.Aggregate(ExactUnitPrice.Parse("0", input.Terms.Unit), (sum, o) => sum.Add(ExactUnitPrice.Parse(Text(o, "value"), input.Terms.Unit)))
                    .Divide(values.Length).Add(ExactUnitPrice.Parse(Text(state.GetProperty("assessment"), "differential"), input.Terms.Unit));
                if (actual != exactPrice) throw Invalid();
            }
            var expected = CrudeIndexedCash.Determine(input.Terms, new(r.Id("id"), Int(r, "revision"), new(Number(r, "quantity"), input.Terms.Unit.Quantity), At(r, "effective_at")),
                (CrudeDeterminationStage)Int(data, "stage"), exactPrice, id, input.Determinations, id, at, At(data, "dueAt"));
            if (expected.Ordinal != Int(data, "ordinal") || expected.PreviousReceiptId != data.OptionalId("previousReceiptId") || expected.PreviousTotalId != data.OptionalId("previousTotalId") ||
                expected.Entitlement != ExactMoney.Parse(Ratio(data, "entitlementNumerator", "entitlementDenominator"), input.Terms.Unit.Currency) ||
                expected.ExactTotal != ExactMoney.Parse(Ratio(data, "totalNumerator", "totalDenominator"), input.Terms.Unit.Currency) || expected.RoundedTotal.Amount != Number(data, "roundedTotal") || expected.Contribution.Amount != Number(data, "contribution")) throw Invalid();
            return;
        }
        var ordinal = input.Events.Length + 1;
        CrudeIndexedCashEvent? fact = kind switch
        {
            "document" => new CrudeIndexedDocument(id, ordinal, at, [.. Rows(data, "determinationIds").Select(x => x.GetGuid())], [.. Rows(data, "adjusts").Select(x => x.GetGuid())]),
            "payment" => Payment(data, id, ordinal, at, input.Terms.Unit.Currency, "determinationId"),
            "credit_application" => new CrudeIndexedCreditApplication(id, ordinal, at, data.Id("payableId"), data.Id("receivableId"), new(Number(data, "amount"), input.Terms.Unit.Currency)),
            _ => null
        };
        if (fact is not null) _ = CrudeIndexedCash.Reconcile(input.Terms, input.Determinations, input.Events.Add(fact), asOf);
    }
    private static CrudeReceiptFeeState? Fees(JsonElement state, Inputs input, DateTimeOffset asOf, JsonElement? candidate = null)
    {
        var h = state.GetProperty("head"); var native = Rows(state, "invoices"); var nativePayments = Rows(state, "payments");
        if (h.OptionalText("handling_fee") is null)
        { if (!native.IsEmpty || !nativePayments.IsEmpty || candidate is not null) throw Invalid(); return null; }
        if (native.Any(i => Int(i, "slot") != 2) || !Rows(state, "invoiceVoids").IsEmpty || !Rows(state, "paymentReversals").IsEmpty) throw Invalid();
        var invoices = native.Select(i => new CrudeCashInvoice(i.Id("id"), CrudeCashComponent.HandlingFee, i.Id("receipt_id"), Int(i, "ordinal"), i.OptionalId("previous_id"), At(i, "effective_at"))).ToImmutableArray();
        var payments = nativePayments.Select(p => new CrudeCashPayment(p.Id("id"), p.Id("invoice_id"), new(Number(p, "amount") * Number(p, "direction"), input.Terms.Unit.Currency), At(p, "effective_at"))).ToImmutableArray();
        if (candidate is { } c)
        {
            var d = c.GetProperty("data");
            if (c.Text("kind") == "fee_invoice") invoices = invoices.Add(new(c.Id("id"), CrudeCashComponent.HandlingFee, d.Id("receiptId"), Int(d, "ordinal"), d.OptionalId("previousId"), At(c, "effectiveAt")));
            else payments = payments.Add(new(c.Id("id"), d.Id("invoiceId"), new(Number(d, "amount") * Number(d, "direction"), input.Terms.Unit.Currency), At(c, "effectiveAt")));
        }
        var terms = new CrudeReceiptFeeTerms(input.Terms.ContractQuantity, new(new(Number(h, "handling_fee"), input.Terms.Unit), Number(h, "handling_fee_direction")),
            At(h, "handling_fee_payment_at"), new(CrudeReceiptCash.RoundingImplementation, input.Terms.DecimalPlaces, CashTieRule.ToEven));
        var result = CrudeReceiptFeeCash.Reconcile(terms, input.Receipts, invoices, payments, asOf);
        foreach (var row in native)
        {
            var computed = result.Invoices.Single(i => i.InvoiceId == row.Id("id"));
            if (computed.Amount.Amount != Number(row, "amount") * Number(row, "direction") || computed.ExactAmount != ExactMoney.Parse(Text(row, "exact_amount"), input.Terms.Unit.Currency).Scale(Number(row, "direction")) || computed.DueAt != At(row, "due_at")) throw Invalid();
        }
        if (candidate is { } check && check.Text("kind") == "fee_invoice")
        {
            var d = check.GetProperty("data"); var expected = result.Invoices.Single(i => i.InvoiceId == check.Id("id"));
            if (expected.Amount.Amount != Number(d, "amount") * Number(d, "direction") || expected.ExactAmount != ExactMoney.Parse(Text(d, "exactAmount"), input.Terms.Unit.Currency).Scale(Number(d, "direction")) || expected.DueAt != At(d, "dueAt")) throw Invalid();
        }
        return result;
    }
}
