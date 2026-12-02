using System.Collections.Immutable;
using System.Globalization;
using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
// BindingId selects one binding of the trade's head revision. A trade with several bindings requires it.
public sealed record GasDailyReadRequest(FuturesReadRequest Context, Guid TradeId, string SelectionPolicy, bool IncludeHistory = true, bool MeasurePerformance = false, Guid? BindingId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GasDailyWriteRequest(FuturesReadRequest Context, Guid TradeId, int ExpectedRevision, Guid OperationId, Guid ObligationId, string Kind, string Status, string Day, [property: JsonRequired] string? Quantity, string Evidence, [property: JsonRequired] Guid? ExpectedPreviousId);

public sealed class GasDailyQuantities(PreviewDatabase database)
{
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static MarketDataException Invalid(string s) => new("gas_quantity_input", s);
    static object Q(ExactQuantity q) => new { q.Numerator, q.Denominator };
    // One booked trade's daily quantities: each physical side's retained contract days and the quantity the policy selects for them.
    internal sealed record Day(Guid ObligationId, string SideCode, string Pipeline, string Zone, string DeliveryPoint, GasDailyContract Contract, GasSelectedQuantity Selected, JsonElement[] Heads, string? QuantityPolicy = null);
    internal sealed record Selection(JsonElement Header, ImmutableArray<Day> Days, ImmutableArray<JsonElement> History, int HeadCount, ImmutableArray<RetainedSideProgram> Programs, double[] Milliseconds);
    // These values live only within the caller's one bound read. A billing page
    // can assess several payments without repeatedly loading the same programs.
    internal sealed record Inputs(JsonElement Header, ImmutableArray<JsonElement> Obligations, ImmutableArray<JsonElement> Heads,
     ImmutableArray<JsonElement> History, ILookup<(int, DateOnly), JsonElement>? ValuationHeads, ImmutableArray<RetainedSideProgram> Programs, double[] Milliseconds);
    internal Task<Selection> Select(NpgsqlConnection c, InputFrame frame, Guid trade, string policy, bool includeHistory, CancellationToken ct, Guid? obligation = null, DateOnly? day = null, Guid? binding = null) =>
     Select(c, frame.ContextId, frame.At, trade, policy, includeHistory, ct, obligation, day, binding);
    internal async Task<Selection> Select(NpgsqlConnection c, Guid? contextId, DateTimeOffset at, Guid trade, string policy, bool includeHistory, CancellationToken ct, Guid? obligation = null, DateOnly? day = null, Guid? binding = null)
     => Select(await Load(c, contextId, at, trade, policy, includeHistory, ct, binding), at, policy, obligation, day);
    // The header is the trade's head revision with one of its bindings: that binding's instrument, the quantity of the
    // revision that booked it, and the gas days it governs. A trade with several bindings requires the binding to be named.
    internal async Task<Inputs> Load(NpgsqlConnection c, Guid? contextId, DateTimeOffset at, Guid trade, string policy, bool includeHistory, CancellationToken ct, Guid? binding = null)
    {
        var timer = Stopwatch.StartNew(); var marks = new List<double>(); void Mark() => marks.Add(timer.Elapsed.TotalMilliseconds - marks.Sum());
        await using (var authority = ScheduleStore.Command(c, "SELECT security.require_gas_quantity_trade($1,$2,false)", database.Manifest.CatalogId, trade)) await authority.ExecuteNonQueryAsync(ct);
        var header = (await PreviewDatabase.Rows(c, """
   SELECT(to_jsonb(r)||jsonb_build_object('instrument_id',b.instrument_id,'quantity',o.quantity,'coverage_from',b.coverage_from,'coverage_to',b.coverage_to,
    'bindings',(SELECT count(*) FROM trading.gas_revision_bindings x WHERE(x.catalog_id,x.trade_id,x.revision)=(r.catalog_id,r.trade_id,r.revision))))::text
   FROM(SELECT * FROM trading.gas_trade_revisions WHERE(catalog_id,trade_id)=($1,$2) ORDER BY revision DESC LIMIT 1)r
   JOIN trading.gas_revision_bindings b ON(b.catalog_id,b.trade_id,b.revision)=(r.catalog_id,r.trade_id,r.revision) AND b.instrument_id=coalesce($3,r.instrument_id)
   CROSS JOIN LATERAL(SELECT o.quantity FROM trading.gas_trade_revisions o
    WHERE(o.catalog_id,o.trade_id,o.instrument_id)=(b.catalog_id,b.trade_id,b.instrument_id) AND o.revision<=r.revision ORDER BY o.revision DESC LIMIT 1)o
   """, [database.Manifest.CatalogId, trade, (object?)binding ?? DBNull.Value], ct)).SingleOrDefault();
        if (header.ValueKind != JsonValueKind.Object) throw new MarketDataException("gas_quantity_binding", "The selected binding is not one of this gas trade's current bindings.");
        // A read that names no binding is of a trade with one. It never chooses among several.
        if (binding is null && header.Text("bindings") != "1")
            throw new MarketDataException("gas_quantity_binding", "This gas trade holds terms for more than one period. Select one of its bindings.");
        var obligations = await PreviewDatabase.Rows(c, """
   SELECT row_to_json(x)::text FROM(SELECT o.*,m.code,m.ratio_n::text,m.ratio_d::text,m.pipeline_code,m.zone_code,m.point_code,m.quantity_policy
   FROM trading.gas_delivery_obligations o JOIN trading.gas_component_terms m USING(catalog_id,instrument_id,slot)
   WHERE(o.catalog_id,o.trade_id,o.instrument_id)=($1,$2,$3) ORDER BY slot)x
   """, [database.Manifest.CatalogId, trade, header.Id("instrument_id")], ct);
        Mark();
        var facility = policy == GasDailyQuantitySelection.FacilityBillingPolicy;
        var heads = await QuantityRows(c, trade, "heads", facility, ct);
        Mark();
        var history = includeHistory ? await QuantityRows(c, trade, "history", facility, ct) : ImmutableArray<JsonElement>.Empty;
        var valuationHeads = policy == GasDailyQuantitySelection.ValuationPolicy ?
         (await GasDeliveryQuantityStore.ReadHeads(c, database.Manifest.CatalogId, trade, header.Id("instrument_id"), ct))
          .ToLookup(h => (int.Parse(h.Text("slot"), CultureInfo.InvariantCulture), DateWorkspace.Date(h.Text("day")))) : null;
        Mark();
        var programs = await new RetainedScheduleStore(database).LoadPrograms(c, header.Id("instrument_id"), contextId, at, ct);
        Mark();
        return new(header, obligations, heads, history, valuationHeads, programs, [.. marks]);
    }
    internal static Selection Select(Inputs input, DateTimeOffset at, string policy, Guid? obligation = null, DateOnly? day = null)
    {
        var timer = Stopwatch.StartNew();
        var (header, obligations, heads, history, valuationHeads, programs, marks) = input;
        var byDay = heads.GroupBy(h => (h.Id("obligation_id"), DateWorkspace.Date(h.Text("day"))))
         .ToDictionary(g => g.Key, g => g.ToArray());
        var days = ImmutableArray.CreateBuilder<Day>();
        foreach (var o in obligations.Where(o => obligation is null || o.Id("id") == obligation))
        {
            var slot = int.Parse(o.Text("slot"), CultureInfo.InvariantCulture); var p = programs.Single(p => p.Slot == slot);
            var booked = ScheduleNumber.Parse(header.Text("quantity")); var scale = new ExactRatio(BigInteger.Parse(o.Text("ratio_n")) * booked.Numerator, BigInteger.Parse(o.Text("ratio_d")) * booked.Denominator);
            // A day the binding does not govern is not this binding's to read or record.
            // A header read for the revision's own instrument alone states no coverage: that instrument governs all its days.
            static DateOnly? Bound(JsonElement header, string name) => header.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? DateWorkspace.Date(value.GetString()!) : null;
            var from = Bound(header, "coverage_from"); var to = Bound(header, "coverage_to");
            foreach (var contract in GasDailyQuantitySelection.ReadContract(p.Program, scale).Where(c => (day is null || c.Day == day) && (from is null || c.Day >= from) && (to is null || c.Day < to)))
            {
                var matching = byDay.GetValueOrDefault((o.Id("id"), contract.Day), []);
                var observations = (valuationHeads is null ? matching : valuationHeads[(slot, contract.Day)]).Select(h => new GasQuantityObservation(h.Id("id"), h.Text("kind"), h.Text("status"), ExactQuantity.FromQuantity(new(ExactDecimal.Parse(h.OptionalText("quantity") ?? "0"), contract.Quantity.Specification)), h.Text("evidence"), h.Text("source"))).ToImmutableArray();
                days.Add(new(o.Id("id"), o.Text("code"), o.Text("pipeline_code"), o.Text("zone_code"), o.Text("point_code"), contract, GasDailyQuantitySelection.Select(contract, observations, policy, at, scale), matching, o.OptionalText("quantity_policy")));
            }
        }
        return new(header, days.ToImmutable(), history, heads.Length, programs, [.. marks, timer.Elapsed.TotalMilliseconds]);
    }
    async Task<bool> MayAmend(NpgsqlConnection c, CancellationToken ct)
    {
        await using var permission = ScheduleStore.Command(c, "SELECT security.trading_access($1,'AmendTrade')", database.Manifest.CatalogId);
        return await permission.ExecuteScalarAsync(ct) is true;
    }
    // Where a day's quantity is recorded, and by whom: on working data, by a reader the trading authority lets amend trades. The record
    // operation refuses by this rule, and a booked trade's read offers day entries only where it holds, with the reason it does not.
    internal async Task<MarketDataException?> RecordRefusal(NpgsqlConnection c, bool working, CancellationToken ct) =>
     !working ? new("historical_read_only", "Return to working data before recording daily quantities.") :
     !await MayAmend(c, ct) ? new("gas_quantity_denied", "Your current role does not have Amend Trade permission.") : null;
    public async Task<object> Read(NpgsqlConnection c, InputFrame frame, GasDailyReadRequest body, CancellationToken ct)
    {
        var s = await Select(c, frame, body.TradeId, body.SelectionPolicy, body.IncludeHistory, ct, binding: body.BindingId);
        var rows = s.Days.Select(d =>
        {
            var (contract, selected) = (d.Contract, d.Selected);
            return new
            {
                obligationId = d.ObligationId,
                sideCode = d.SideCode,
                pipeline = d.Pipeline,
                zone = d.Zone,
                deliveryPoint = d.DeliveryPoint,
                day = contract.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                contract.Start,
                contract.End,
                quantitySpecification = contract.Quantity.Specification,
                contractual = Q(contract.Quantity),
                selected = Q(selected.Quantity),
                normalizedInput = Q(selected.NormalizedQuantity),
                selected.Kind,
                selected.RevisionId,
                selected.Evidence,
                provenance = selected.Provenance.IsDefault ? null : (object)selected.Provenance,
                quantityPolicy = d.QuantityPolicy ?? "contract",
                contract.Root,
                contract.Instruction,
                contract.Grid,
                heads = d.Heads.Select(h => new { id = h.Id("id"), kind = h.Text("kind"), status = h.Text("status"), quantity = h.OptionalText("quantity"), evidence = h.Text("evidence"), revision = int.Parse(h.Text("revision"), CultureInfo.InvariantCulture) })
            };
        }).ToArray();
        var delivery = await PhysicalDeliveryViews.Gas(c, body.TradeId, s, frame, body.SelectionPolicy, ct);
        var ms = s.Milliseconds;
        return new
        {
            tradeId = body.TradeId,
            expectedRevision = int.Parse(s.Header.Text("revision"), CultureInfo.InvariantCulture),
            body.SelectionPolicy,
            canWrite = body.SelectionPolicy != GasDailyQuantitySelection.FacilityBillingPolicy && await MayAmend(c, ct),
            rows,
            delivery,
            history = s.History,
            scope = "daily_delivery_quantity_inputs_only",
            valuationEffect = s.Days.Any(d => d.QuantityPolicy is not null) ? GasDailyQuantitySelection.ValuationPolicy : "contractual_pv_unchanged",
            historyLimit = 100,
            performance = body.MeasurePerformance ? new { metadataMs = ms[0], headsMs = ms[1], historyMs = ms[2], programsMs = ms[3], selectionMs = ms[4], headCount = s.HeadCount, programCount = s.Programs.Length, uniquePrograms = s.Programs.Select(p => p.Identity.ContentDigest).Distinct().Count(), dayCount = rows.Length } : null
        };
    }
    internal async Task<ImmutableArray<JsonElement>> QuantityRows(NpgsqlConnection c, Guid trade, string mode, bool facility, CancellationToken ct)
    {
        await using var query = ScheduleStore.Command(c, facility ? "SELECT security.read_trade_facility_final_quantities($1,$2,$3)::text" : "SELECT security.read_gas_quantity_rows($1,$2,$3)::text", database.Manifest.CatalogId, trade, mode);
        var result = JsonSerializer.Deserialize<JsonElement>((string)(await query.ExecuteScalarAsync(ct))!);
        return [.. result.EnumerateArray()];
    }
    public async Task<object> History(NpgsqlConnection c, Guid trade, CancellationToken ct)
    {
        await using (var authority = ScheduleStore.Command(c, "SELECT security.require_gas_quantity_trade($1,$2,false)", database.Manifest.CatalogId, trade)) await authority.ExecuteNonQueryAsync(ct);
        return new { tradeId = trade, history = await QuantityRows(c, trade, "history", false, ct), historyLimit = 100 };
    }
    public async Task<JsonElement> Status(NpgsqlConnection c, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw Invalid("Supply the retained operation identity.");
        await using var q = ScheduleStore.Command(c, "SELECT security.gas_quantity_status($1,$2,NULL)::text", database.Manifest.CatalogId, operation);
        return JsonSerializer.Deserialize<JsonElement>((string)(await q.ExecuteScalarAsync(ct))!);
    }
    public async Task<JsonElement> Save(NpgsqlConnection c, InputFrame frame, GasDailyWriteRequest body, CancellationToken ct)
    {
        if (body.Context is not { Convention: PhysicalGasStore.Convention, KnowledgeMode: "current", ContextId: null }) throw Invalid("Choose a current gas recording context.");
        _ = DateWorkspace.Date(body.Day);
        var payload = JsonSerializer.Serialize(body, Json);
        // Replays retain their original outcome even after a later correction.
        await using (var retry = ScheduleStore.Command(c, "SELECT security.gas_quantity_status($1,$2,$3::jsonb)::text", database.Manifest.CatalogId, body.OperationId, payload))
            if (await retry.ExecuteScalarAsync(ct) is string prior) { var result = JsonSerializer.Deserialize<JsonElement>(prior); if (result.TryGetProperty("revisionId", out _)) return result; }
        if (body.Quantity is { } text) { var n = ExactDecimal.Parse(text); if (n.CompareTo(default) < 0) throw Invalid("Quantities must be nonnegative native interval totals."); }
        var context = await TradingBookingRead.Run(database, c, frame, (data, pinned) => Task.FromResult(pinned.ContextId ?? throw Invalid("Capture the selected certified recording context.")), ct);
        await using var q = ScheduleStore.Command(c, "SELECT security.record_gas_daily_quantity($1,$2::jsonb,$3,$4)::text", database.Manifest.CatalogId, payload, frame.At, context);
        return JsonSerializer.Deserialize<JsonElement>((string)(await q.ExecuteScalarAsync(ct))!);
    }
}
