using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Lng;
using OpenEtrm.MarketData.Trading;
namespace OpenEtrm.Api;

public sealed class LngCargoCashStore(PreviewDatabase database)
{
    private Guid Catalog => database.Manifest.CatalogId;
    private static string Text(JsonElement r, string key) => r.GetProperty(key).ValueKind == JsonValueKind.String ? r.Text(key) : r.GetProperty(key).GetRawText();
    private static ExactDecimal Number(JsonElement r, string key) => ExactDecimal.Parse(Text(r, key));
    private static int Int(JsonElement r, string key) => r.GetProperty(key).GetInt32();
    private static DateTimeOffset At(JsonElement r, string key) => CrudeLifecycleStore.Time(r, key);
    private static ImmutableArray<JsonElement> Rows(JsonElement r, string key) => [.. r.GetProperty(key).EnumerateArray()];
    private static MarketDataException Invalid() => new("lng_cash_history", "The retained LNG certificate, component and cash facts must reproduce exactly.");
    private Task<(ScheduleContext Context, DateTimeOffset At, bool Working)> Scope(NpgsqlConnection c, FacilityQuantityContext context, ScheduleContext? selected, CancellationToken ct)
        => new OperationalBusinessContext(database).Admit(c, context, selected, "lng_cash_context", ct);
    private Task<T> Bound<T>(NpgsqlConnection c, (ScheduleContext Context, DateTimeOffset At, bool Working) scope, Func<Task<T>> read, CancellationToken ct)
        => new OperationalBusinessContext(database).ReadBound(c, scope, read, ct);
    private Task<JsonElement> Native(NpgsqlConnection c, Guid trade, CancellationToken ct) => LifecycleNative.Read(c, "SELECT security.read_lng_cash($1,$2)::text", ct, Catalog, trade);
    private static LngCargoStage Stage(string value) => value switch { "load" => LngCargoStage.Load, "discharge" => LngCargoStage.Discharge, _ => throw Invalid() };
    private static LngCertificateQuality Quality(string value) => value switch { "conforming" => LngCertificateQuality.Conforming, "off_specification" => LngCertificateQuality.OffSpecification, "unassessed" => LngCertificateQuality.Unassessed, _ => throw Invalid() };
    private static QuantitySpecification Specification(JsonElement row)
    {
        var revision = new ReferenceRevision(row.Id("catalog_id"), row.Id("revision_id"));
        ReferenceKey Key(string key) => new(revision, row.Text(key));
        return new(Key("code"), Key("commodity_code"), Key("basis_code"), Key("unit_code"), Key("dimension_code"));
    }
    private static LngCargoQuantity Quantity(JsonElement row, JsonElement input, JsonElement energy, JsonElement? conversion, string amount)
    {
        var target = Specification(energy); LngMassEnergyConversion? factor = null;
        if (conversion is { } value && value.ValueKind != JsonValueKind.Null)
            factor = new(new(target.Key.Revision, value.Text("code")), Specification(input), target, Number(value, "energy_per_mass"), value.Text("implementation"));
        return new(new(Number(row, amount), Specification(input).Key), target, factor);
    }
    private sealed record Component(LngCertifiedCashComponent Terms, ImmutableArray<LngCargoCashDetermination> Determinations, ImmutableArray<DocumentedCashEvent> Events);
    private sealed record Inputs(ImmutableArray<LngCargoCertificate> Certificates, ImmutableArray<Component> Components);
    private static Inputs Parse(JsonElement state)
    {
        var h = state.GetProperty("head"); var revision = new ReferenceRevision(h.Id("reference_catalog_id"), h.Id("reference_revision_id"));
        var unit = new PriceUnit(new(revision, h.Text("currency_code")), new(revision, h.Text("energy_quantity_code")), ExactDecimal.Parse("1"));
        var certificates = Rows(state, "certificates").Select(r =>
        {
            var qty = Quantity(r, r.GetProperty("input_spec"), r.GetProperty("energy_spec"), r.GetProperty("conversion"), "original_quantity");
            if (qty.Energy.Amount != Number(r, "gross_energy")) throw Invalid();
            return new LngCargoCertificate(r.Id("id"), Int(r, "revision"), r.OptionalId("previous_id"), Stage(r.Text("stage")), qty,
                Quality(r.Text("quality")), At(r, "completed_at"), At(r, "effective_at"), r.Text("quality_evidence"));
        }).ToImmutableArray();
        LngCargoCash.ValidateCertificates(certificates);
        var components = Rows(state, "components").Select(component =>
        {
            var slot = Int(component, "slot");
            var terms = new LngCertifiedCashComponent(h.Id("trade_id"), h.Id("instrument_id"), slot, Stage(component.Text("stage")),
                component.Text("basis") switch { "certified_energy" => LngCargoCashBasis.CertifiedEnergy, "fixed_per_cargo" => LngCargoCashBasis.FixedPerCargo, _ => throw Invalid() },
                unit, Number(component, "amount"), Number(component, "direction"), Int(h, "decimal_places"), At(component, "dueAt"));
            var determinations = Rows(state, "determinations").Where(d => Int(d, "slot") == slot).Select(d => new LngCargoCashDetermination(d.Id("id"), terms,
                certificates.Single(r => r.Id == d.Id("certificate_id")), At(d, "effective_at"), At(d, "due_at"), Int(d, "ordinal"), d.OptionalId("previous_id"),
                ExactMoney.Parse(Text(d, "exact_amount"), unit.Currency), new(Number(d, "rounded_total"), unit.Currency), new(Number(d, "contribution"), unit.Currency))).ToImmutableArray();
            var ordered = Rows(state, "documents").Select(r => (Kind: "document", Row: r)).Concat(Rows(state, "cashPayments").Select(r => (Kind: "payment", Row: r)))
                .Concat(Rows(state, "creditApplications").Select(r => (Kind: "credit_application", Row: r))).Where(r => Int(r.Row, "slot") == slot).OrderBy(r => Int(r.Row, "version"));
            var events = ordered.Select((entry, n) => Event(entry.Kind, entry.Row.Id("id"), n + 1, At(entry.Row, "effective_at"), entry.Row, unit.Currency, true)).ToImmutableArray();
            return new Component(terms, determinations, events);
        }).ToImmutableArray();
        return new(certificates, components);
    }
    private static DocumentedCashEvent Event(string kind, Guid id, int ordinal, DateTimeOffset at, JsonElement data, ReferenceKey currency, bool stored) => kind switch
    {
        "document" => new DocumentedCashDocument(id, ordinal, at, [.. Rows(data, stored ? "determinations" : "determinationIds").Select(x => x.GetGuid())], [.. Rows(data, "adjusts").Select(x => x.GetGuid())]),
        "payment" => new DocumentedCashAllocatedPayment(id, ordinal, at, new(Number(data, "amount"), currency),
            [.. Rows(data, "allocations").Select(a => new DocumentedCashAllocation(a.Id("determinationId"), new(Number(a, "amount"), currency)))]),
        "credit_application" => new DocumentedCashCreditApplication(id, ordinal, at, data.Id(stored ? "payable_id" : "payableId"), data.Id(stored ? "receivable_id" : "receivableId"), new(Number(data, "amount"), currency)),
        _ => throw Invalid()
    };
    public async Task<object> Read(NpgsqlConnection c, LngCashReadRequest request, ScheduleContext? selected, CancellationToken ct)
    {
        var scope = await Scope(c, request.Context, selected, ct);
        return await Bound(c, scope, async () =>
        {
            var state = await Native(c, request.TradeId, ct); var input = Parse(state); var h = state.GetProperty("head");
            var cash = input.Components.Select(component => (Component: component, State: LngCargoCash.Reconcile(component.Terms, component.Determinations, component.Events, scope.At))).ToArray();
            string Total(Func<DocumentedCashState, Money> selector) => cash.Aggregate(default(ExactDecimal), (sum, p) => sum + selector(p.State).Amount).ToString();
            string? Energy(LngCargoStage stage) => input.Certificates.LastOrDefault(r => r.Stage == stage)?.Quantity.Energy.Amount.ToString();
            var quantities = await PreviewDatabase.Rows(c, """
                SELECT row_to_json(x)::text FROM(
                 SELECT q.code,co.name commodity_name,q.unit_code,q.basis_code,q.dimension_code,u.symbol,NULL::text conversion_code,NULL::text energy_per_mass
                 FROM ref_data.quantity_specifications q
                 JOIN ref_data.commodities co ON(co.catalog_id,co.revision_id,co.code)=(q.catalog_id,q.revision_id,q.commodity_code)
                 JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(q.catalog_id,q.revision_id,q.unit_code)
                 WHERE(q.catalog_id,q.revision_id,q.code)=($1,$2,$3)
                 UNION ALL
                 SELECT q.code,co.name commodity_name,q.unit_code,q.basis_code,q.dimension_code,u.symbol,f.code,trim_scale(f.energy_per_mass)::text
                 FROM ref_data.lng_mass_energy_conversions f JOIN ref_data.quantity_specifications q
                 ON(q.catalog_id,q.revision_id,q.code)=(f.catalog_id,f.revision_id,f.mass_quantity_code)
                 JOIN ref_data.commodities co ON(co.catalog_id,co.revision_id,co.code)=(q.catalog_id,q.revision_id,q.commodity_code)
                 JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(q.catalog_id,q.revision_id,q.unit_code)
                 WHERE(f.catalog_id,f.revision_id,f.energy_quantity_code,f.product_code)=($1,$2,$3,$4))x
                """, [h.Id("reference_catalog_id"), h.Id("reference_revision_id"), h.Text("energy_quantity_code"), h.Text("product_code")], ct);
            return new
            {
                context = scope.Context,
                at = scope.At,
                historical = !scope.Working,
                state = Presentation(state),
                quantityOptions = quantities,
                display = new { quantityUnit = h.Text("quantity_unit"), currency = h.Text("currency_label") },
                physical = new { forecastEnergy = Text(h, "energy_quantity"), loadEnergy = Energy(LngCargoStage.Load), dischargeEnergy = Energy(LngCargoStage.Discharge) },
                cash = new
                {
                    determined = input.Components.SelectMany(p => p.Determinations).Aggregate(default(ExactDecimal), (sum, d) => sum + d.Contribution.Amount).ToString(),
                    paid = Total(s => s.Paid),
                    payable = Total(s => s.Payable),
                    receivable = Total(s => s.Receivable),
                    unissuedPayable = Total(s => s.UnissuedPayable),
                    unissuedReceivable = Total(s => s.UnissuedReceivable),
                    components = cash.Select(p => new
                    {
                        slot = p.Component.Terms.Slot,
                        determined = p.Component.Determinations.Aggregate(default(ExactDecimal), (sum, d) => sum + d.Contribution.Amount).ToString(),
                        paid = p.State.Paid.Amount.ToString(),
                        payable = p.State.Payable.Amount.ToString(),
                        receivable = p.State.Receivable.Amount.ToString(),
                        balances = p.State.Balances.Select(b => new { b.DeterminationId, b.DocumentId, amount = b.Amount.Amount.ToString(), paid = b.Paid.Amount.ToString(), applied = b.Applied.Amount.ToString(), open = b.Open.Amount.ToString(), b.DueAt })
                    })
                }
            };
        }, ct);
    }
    private static JsonNode? Presentation(JsonElement value, string? field = null) => value.ValueKind switch
    {
        JsonValueKind.Object => new JsonObject(value.EnumerateObject().Select(p => new KeyValuePair<string, JsonNode?>(p.Name, Presentation(p.Value, p.Name)))),
        JsonValueKind.Array => new JsonArray(value.EnumerateArray().Select(v => Presentation(v)).ToArray()),
        JsonValueKind.Number when field is "original_quantity" or "energy_quantity" or "forecast_energy" or "gross_energy" or "energy_per_mass" or "fixed_price" or "amount" or "exact_amount" or "rounded_total" or "contribution" => JsonValue.Create(value.GetRawText()),
        _ => JsonNode.Parse(value.GetRawText())
    };
    private static FacilityQuantityContext Context(JsonElement body) => body.GetProperty("context").Deserialize<FacilityQuantityContext>(JsonSerializerOptions.Web) ?? throw Invalid();
    private async Task<JsonElement> Prepare(NpgsqlConnection c, (ScheduleContext Context, DateTimeOffset At, bool Working) scope, JsonElement body, string kind, CancellationToken ct, bool capturedWorkingPreview = false)
    {
        if (!scope.Working)
        {
            if (!capturedWorkingPreview) throw new MarketDataException("historical_read_only", "Return to working data to review new LNG operating facts.");
            var request = JsonNode.Parse(body.GetRawText())!.AsObject();
            request["context"] = JsonSerializer.SerializeToNode(new FacilityQuantityContext(scope.Context.EffectiveOn ?? throw Invalid(), "current", null, OperationalBusinessContext.Convention), JsonSerializerOptions.Web);
            body = JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web);
        }
        var preview = await LifecycleNative.Read(c, "SELECT security.preview_lng_cash($1,$2,$3::jsonb,$4,$5)::text", ct, Catalog, kind, body.GetRawText(), scope.At, scope.Context.ContextId!.Value);
        await Verify(c, await Native(c, body.Id("tradeId"), ct), preview.GetProperty("calculation"), scope.At, ct);
        return preview;
    }
    public async Task<JsonElement> Preview(NpgsqlConnection c, JsonElement body, string kind, ScheduleContext? selected, CancellationToken ct)
    {
        var scope = await Scope(c, Context(body), selected, ct);
        return await Bound(c, scope, () => Prepare(c, scope, body, kind, ct, database.AssistantRequest?.Invoke()?.CapturedWorkingRead == true), ct);
    }
    public Task<JsonElement> Status(NpgsqlConnection c, Guid operation, CancellationToken ct)
        => LifecycleNative.Read(c, "SELECT security.lng_cash_status($1,$2,NULL)::text", ct, Catalog, operation);
    public async Task<JsonElement> Save(NpgsqlConnection c, JsonElement body, string kind, CancellationToken ct, Action validate)
    {
        var old = await LifecycleNative.Read(c, "SELECT security.lng_cash_status($1,$2,$3::jsonb||jsonb_build_object('commandKind',$4::text))::text", ct, Catalog, body.Id("operationId"), body.GetRawText(), kind);
        if (old.TryGetProperty("eventId", out _)) return old;
        validate(); var scope = await Scope(c, Context(body), null, ct);
        _ = await Bound(c, scope, () => Prepare(c, scope, body, kind, ct), ct);
        return await LifecycleNative.Read(c, "SELECT security.record_lng_cash($1,$2,$3::jsonb,$4,$5)::text", ct, Catalog, kind, body.GetRawText(), scope.At, scope.Context.ContextId!.Value);
    }
    private static async Task Verify(NpgsqlConnection c, JsonElement state, JsonElement calculation, DateTimeOffset asOf, CancellationToken ct)
    {
        var input = Parse(state);
        foreach (var component in input.Components) _ = LngCargoCash.Reconcile(component.Terms, component.Determinations, component.Events, asOf);
        if (calculation.GetProperty("unchanged").GetBoolean()) return;
        var data = calculation.GetProperty("data"); var id = calculation.Id("id"); var at = At(calculation, "effectiveAt"); var kind = calculation.Text("kind");
        if (kind == "certificate")
        {
            var head = state.GetProperty("head"); var revision = new ReferenceRevision(head.Id("reference_catalog_id"), head.Id("reference_revision_id"));
            var units = await UnitOperations.ReadConverter(c, revision, ct); var energy = units.Specification(new(revision, head.Text("energy_quantity_code")));
            var original = units.Specification(new(revision, data.Text("quantityCode"))); LngMassEnergyConversion? conversion = null;
            if (data.OptionalText("conversionCode") is { } code)
            {
                var factors = await PreviewDatabase.Rows(c, "SELECT row_to_json(f)::text FROM ref_data.lng_mass_energy_conversions f WHERE(catalog_id,revision_id,code)=($1,$2,$3)", [revision.CatalogId, revision.RevisionId, code], ct);
                var factor = factors.Single(); conversion = new(new(revision, code), original, energy, Number(factor, "energy_per_mass"), factor.Text("implementation"));
            }
            var quantity = new LngCargoQuantity(new(Number(data, "originalQuantity"), original.Key), energy, conversion);
            if (quantity.Energy.Amount != Number(data, "grossEnergy")) throw Invalid();
            LngCargoCash.ValidateCertificates(input.Certificates.Add(new(id, Int(data, "revision"), data.OptionalId("previousId"), Stage(data.Text("stage")), quantity,
                Quality(data.Text("quality")), At(data, "completedAt"), at, data.Text("qualityEvidence")))); return;
        }
        var selected = input.Components.Single(p => p.Terms.Slot == Int(data, "slot"));
        if (kind == "determination")
        {
            var expected = LngCargoCash.Determine(selected.Terms, input.Certificates.Single(r => r.Id == data.Id("certificateId")), selected.Determinations, id, at, At(data, "dueAt"));
            if (expected.Ordinal != Int(data, "ordinal") || expected.PreviousId != data.OptionalId("previousId") || expected.ExactTotal != ExactMoney.Parse(Text(data, "exactAmount"), selected.Terms.Unit.Currency) ||
                expected.RoundedTotal.Amount != Number(data, "roundedTotal") || expected.Contribution.Amount != Number(data, "contribution")) throw Invalid();
            return;
        }
        var fact = Event(kind, id, selected.Events.Length + 1, at, data, selected.Terms.Unit.Currency, false);
        _ = LngCargoCash.Reconcile(selected.Terms, selected.Determinations, selected.Events.Add(fact), asOf);
    }
}
