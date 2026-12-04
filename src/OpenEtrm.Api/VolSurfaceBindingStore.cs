using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingSetupRequest(Guid SnapshotId, ImmutableArray<VolSurfaceProductRef> Products);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingReadRequest(ScheduleContext Context, DateTimeOffset AsOf, ImmutableArray<VolSurfaceProductRef> Products);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingHistoryRequest(ScheduleContext Context, DateTimeOffset AsOf, VolSurfaceProductRef Product, int Offset, int Limit);

/// <summary>A dated revision of a product's certified volatility surface binding (D512 Increment 2 / D514).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingCommand(Guid RequestId, VolSurfaceProductRef Product, int ExpectedRevision,
    VolSurfaceDefinitionSelection Definition, DateTimeOffset? EffectiveAt, string Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingRecordRequest(ScheduleContext Context, DateTimeOffset AsOf, VolSurfaceBindingCommand Command);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceBindingStatusRequest(Guid RequestId);

public sealed record VolSurfaceBindingDefinitionSummary(Guid Id, int Version, string Code, string Name, string Model, string SolverPolicy,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TransportWingRule = null);

public sealed record VolSurfaceBindingRevision(Guid Id, VolSurfaceProductRef Product, int Revision, Guid? PreviousId,
    VolSurfaceBindingDefinitionSummary Definition, DateTimeOffset? EffectiveAt, DateTimeOffset KnownAt, string Reason);

public sealed record VolSurfaceBindingState(VolSurfaceProductRef Stated, VolSurfaceProductRef Product, string Status,
    VolSurfaceBindingRevision? Selected, int HeadRevision);

/// <summary>Exact per-product binding and stored surface revision pinned on a retained vol_surface_bound_v1 risk job.</summary>
public sealed record RetainedVolSurfaceBinding(
    Guid DefinitionRevisionId,
    VolSurfaceProductRef Product,
    Guid BindingId,
    int BindingRevision,
    Guid DefinitionId,
    int DefinitionVersion,
    Guid SurfaceRevisionId,
    string Model,
    string SolverPolicy);

/// <summary>Worker-fenced surface payload returned by risk.read_job_vol_surfaces(job_id, token).</summary>
public sealed record WorkerBoundVolSurface(
    Guid DefinitionRevisionId,
    VolSurfaceProductRef Product,
    Guid BindingId,
    int BindingRevision,
    Guid DefinitionId,
    int DefinitionVersion,
    string DefinitionCode,
    string DefinitionName,
    string Model,
    string SolverPolicy,
    Guid SurfaceRevisionId,
    DateTimeOffset ValuationAt,
    Guid? CloseId,
    bool InputsRevised,
    ImmutableArray<Guid> Inputs,
    JsonNode Content,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TransportWingRule = null)
{
    internal RetainedVolSurfaceBinding Retained => new(DefinitionRevisionId, Product, BindingId, BindingRevision,
        DefinitionId, DefinitionVersion, SurfaceRevisionId, Model, SolverPolicy);
}

internal sealed record VolSurfaceBindingAdmission(Guid Catalog, Guid Context, DateTimeOffset AsOf,
    ImmutableArray<VolSurfaceProductRef> Products, bool Writing, DateTimeOffset Until) : ICommitAdmission
{
    public async Task RequireCommit(NpgsqlConnection c, CancellationToken ct)
    {
        foreach (var product in Products)
        {
            await using var q = ScheduleStore.Command(c, "SELECT security.require_vol_surface_binding_commit($1,$2,$3,$4::jsonb,$5,$6)",
                Catalog, Context, AsOf, JsonSerializer.Serialize(product, VolSurfaceBindingStore.Json), Writing, Until);
            await q.ExecuteNonQueryAsync(ct);
        }
    }
}

/// <summary>D512 Increment 2 (D514): reads and records certified per-product volatility surface bindings in market_data without ReadTrades,
/// and resolves bound stored surfaces for vol_surface_bound_v1 valuation and worker replay.</summary>
internal sealed class VolSurfaceBindingStore(PreviewDatabase database)
{
    internal static readonly JsonSerializerOptions Json = CurveMarkEditorEndpoints.Json;
    private Guid Catalog => database.Manifest.CatalogId;
    private static string Body<T>(T value) => JsonSerializer.Serialize(value, Json);
    private static Task<JsonElement> Result(NpgsqlConnection c, string sql, CancellationToken ct, params object[] values) =>
        LifecycleNative.Read(c, sql, ct, values);

    internal static void Map(RouteGroupBuilder api, PreviewDatabase database,
        Func<HttpContext, Func<PreviewSession, Task<IResult>>, Task<IResult>> locked, Func<PreviewSession, string> profile,
        Func<PreviewSession, Guid, InputFrame> frame)
    {
        var routes = api.MapGroup("/vol-surface-bindings");
        var store = new VolSurfaceBindingStore(database);
        void Post<TRequest, TResponse>(string route, Func<NpgsqlConnection, PreviewSession, TRequest, CancellationToken, Task<TResponse>> action)
            where TRequest : class
        {
            Task<IResult> Handle(HttpContext http) => locked(http, async session =>
            {
                var body = await http.Request.ReadFromJsonAsync<TRequest>(Json, http.RequestAborted)
                    ?? throw new JsonException("Supply the volatility surface binding request.");
                var result = await database.WithIdentity(profile(session), null, (c, ct) => action(c, session, body, ct), http.RequestAborted);
                return Results.Ok(result);
            });
            routes.MapPost(route, (Func<HttpContext, Task<IResult>>)Handle);
        }
        Post<VolSurfaceBindingSetupRequest, object>("/setup", (c, s, r, ct) => store.Setup(c, s, frame(s, r.SnapshotId), r, ct));
        Post<VolSurfaceBindingReadRequest, ImmutableArray<VolSurfaceBindingState>>("/read", store.Read);
        Post<VolSurfaceBindingHistoryRequest, JsonElement>("/history", store.History);
        Post<VolSurfaceBindingRecordRequest, JsonElement>("/record", store.Record);
        Post<VolSurfaceBindingStatusRequest, JsonElement>("/status", store.Status);
    }

    internal static VolSurfaceProductRef NormalizeProduct(VolSurfaceProductRef? product)
    {
        if (product is null || product.ReferenceCatalogId == Guid.Empty || product.ReferenceRevisionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(product.Code))
            throw new MarketDataException("vol_surface_binding_product", "Select an exact listed futures option product.");
        return product with { Code = product.Code.Trim() };
    }

    internal static VolSurfaceBindingCommand NormalizeCommand(VolSurfaceBindingCommand? command)
    {
        if (command is null || command.RequestId == Guid.Empty || command.ExpectedRevision < 0 ||
            string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500)
            throw new MarketDataException("vol_surface_binding_input", "State the request identity, expected revision, target published definition and reason.");
        var product = NormalizeProduct(command.Product);
        if (command.Definition is null || command.Definition.Id == Guid.Empty ||
            command.Definition.Version is < 1 or > VolSurfaceDefinitions.MaxVersion)
            throw new MarketDataException("vol_surface_binding_input", "Select an exact published volatility surface definition version.");
        return command with { Product = product, Reason = command.Reason.Trim() };
    }

    internal static async Task<ImmutableArray<VolSurfaceBindingState>> ReadActive(NpgsqlConnection c, Guid catalog, Guid contextId,
        DateTimeOffset asOf, ImmutableArray<VolSurfaceProductRef> products, CancellationToken ct)
    {
        if (products.IsDefaultOrEmpty) return [];
        var normalized = products.Select(NormalizeProduct).ToImmutableArray();
        var rows = await Result(c, "SELECT security.read_vol_surface_bindings($1,$2,$3,$4::jsonb)::text", ct,
            catalog, contextId, asOf, Body(normalized));
        return rows.Deserialize<ImmutableArray<VolSurfaceBindingState>>(Json);
    }

    internal static async Task<ImmutableDictionary<(Guid DefinitionRevisionId, VolSurfaceProductRef Product), WorkerBoundVolSurface>>
        ReadWorkerSurfaces(NpgsqlConnection c, Guid jobId, Guid lease, JsonNode? expectedPinned, CancellationToken ct)
    {
        var expected = expectedPinned?.Deserialize<ImmutableArray<RetainedVolSurfaceBinding>>(RiskJobs.Json)
            ?? throw new MarketDataException("risk_job_input", "A surface-backed risk job must retain its exact pinned volatility surfaces.");
        string raw;
        try
        {
            await using var cmd = ScheduleStore.Command(c, "SELECT risk.read_job_vol_surfaces($1,$2)::text", jobId, lease);
            raw = (string)(await cmd.ExecuteScalarAsync(ct))!;
        }
        catch (PostgresException p) when (p.SqlState == "P0001" && RefusalCode(p.MessageText))
        {
            throw new MarketDataException(p.MessageText, Refusal(p.MessageText), p);
        }
        var surfaces = JsonSerializer.Deserialize<ImmutableArray<WorkerBoundVolSurface>>(raw, Json);
        if (surfaces.Length != expected.Length ||
            !surfaces.Select(s => s.Retained).SequenceEqual(expected))
            throw new MarketDataException("risk_job_input", "The worker-fenced volatility surfaces differ from the job's admitted pins.");
        return surfaces.ToImmutableDictionary(s => (s.DefinitionRevisionId, s.Product));
    }

    internal static async Task<(BoundVolSurface Surface, RetainedVolSurfaceBinding Pin)> ResolveBoundSurface(
        NpgsqlConnection c, Guid catalog, PreviewData data, InputFrame frame, MarketSnapshot snapshot, DateOnly businessDate,
        VolSurfaceProductRef product, OptionNumericalPolicy requiredSolver,
        ImmutableDictionary<(Guid DefinitionRevisionId, VolSurfaceProductRef Product), WorkerBoundVolSurface>? workerSurfaces,
        CancellationToken ct)
    {
        var normalizedProduct = NormalizeProduct(product);
        if (workerSurfaces is not null)
        {
            if (!workerSurfaces.TryGetValue((data.DefinitionRevision.RevisionId, normalizedProduct), out var ws))
                throw new MarketDataException("vol_surface_binding_missing",
                    $"Option product '{normalizedProduct.Code}' has no pinned volatility surface in this retained job.");
            if (ws.SolverPolicy != requiredSolver.Id)
                throw new MarketDataException("vol_surface_solver_policy",
                    $"Option product '{normalizedProduct.Code}': bound surface uses solver policy '{ws.SolverPolicy}', which does not match valuation policy '{requiredSolver.Id}'.");
            var framePins = frame.ObservationIds.ToHashSet();
            if (ws.InputsRevised || ws.CloseId != frame.OriginCloseId || ws.ValuationAt != snapshot.ValuationAt ||
                ws.Inputs.Any(id => !framePins.Contains(id)))
                throw new MarketDataException("vol_surface_stale",
                    $"Option product '{normalizedProduct.Code}': the pinned volatility surface revision is stale for this close.");
            var decoded = VolSurfaceStore.DecodeContent(ws.Content);
            var anchor = new VolSurfaceAnchorRef(ws.BindingId, ws.DefinitionId, ws.DefinitionVersion, ws.SurfaceRevisionId);
            return (new BoundVolSurface(anchor, normalizedProduct.Code, ws.Model, ws.SolverPolicy, ws.ValuationAt, decoded,
                ws.Inputs.ToImmutableHashSet(), ws.InputsRevised) { TransportWingRule = ws.TransportWingRule }, ws.Retained);
        }

        var contextId = snapshot.Knowledge?.ContextId
            ?? throw new MarketDataException("vol_surface_binding_context", "Surface-backed valuation requires a certified knowledge context.");
        var states = await ReadActive(c, catalog, contextId, snapshot.ValuationAt, [normalizedProduct], ct);
        var state = states.SingleOrDefault();
        if (state is null || state.Status != "bound" || state.Selected is not { } binding)
            throw new MarketDataException("vol_surface_binding_missing",
                $"Option product '{normalizedProduct.Code}' has no certified volatility surface binding active at this close.");
        if (binding.Definition.SolverPolicy != requiredSolver.Id)
            throw new MarketDataException("vol_surface_solver_policy",
                $"Option product '{normalizedProduct.Code}': bound surface definition '{binding.Definition.Code}' v{binding.Definition.Version} uses solver policy '{binding.Definition.SolverPolicy}', which does not match valuation policy '{requiredSolver.Id}'.");

        await using var read = ScheduleStore.Command(c,
            "SELECT security.read_bound_vol_surface($1,$2,$3::jsonb,$4,$5::uuid,$6,$7,$8::uuid,$9::integer)::text",
            catalog, data.DefinitionRevision.RevisionId, Body(normalizedProduct), businessDate,
            (object?)frame.OriginCloseId ?? DBNull.Value, snapshot.ValuationAt, frame.ObservationIds.ToArray(),
            binding.Definition.Id, binding.Definition.Version);
        var rawSurface = await read.ExecuteScalarAsync(ct) as string;
        if (rawSurface is null)
            throw new MarketDataException("vol_surface_missing",
                $"Option product '{normalizedProduct.Code}' has no fitted volatility surface for bound definition '{binding.Definition.Code}' v{binding.Definition.Version} at this close.");
        var node = JsonNode.Parse(rawSurface)!.AsObject();
        var solverPolicy = node["solverPolicy"]!.GetValue<string>();
        if (solverPolicy != requiredSolver.Id)
            throw new MarketDataException("vol_surface_solver_policy",
                $"Option product '{normalizedProduct.Code}': fitted surface uses solver policy '{solverPolicy}', which does not match valuation policy '{requiredSolver.Id}'.");
        var inputsRevised = node["inputsRevised"]!.GetValue<bool>();
        var pinsMatch = node["pinsMatch"]!.GetValue<bool>();
        if (inputsRevised || !pinsMatch)
            throw new MarketDataException("vol_surface_stale",
                $"Option product '{normalizedProduct.Code}': the bound volatility surface revision is stale because market inputs changed or differ from this close.");
        var surfaceRevisionId = node["revision"]!.GetValue<Guid>();
        var valuationAt = node["valuationAt"]!.GetValue<DateTimeOffset>();
        var modelId = node["model"]!.GetValue<string>();
        var inputIds = node["inputs"]!.AsArray().Select(n => n!.GetValue<Guid>()).ToImmutableHashSet();
        var transportWingRule = node["transportWingRule"] is JsonValue wingValue && wingValue.TryGetValue<string>(out var wingRule)
            ? wingRule : binding.Definition.TransportWingRule;
        var result = VolSurfaceStore.DecodeContent(node["content"]!);
        var anchorRef = new VolSurfaceAnchorRef(binding.Id, binding.Definition.Id, binding.Definition.Version, surfaceRevisionId);
        var pin = new RetainedVolSurfaceBinding(data.DefinitionRevision.RevisionId, normalizedProduct, binding.Id, binding.Revision,
            binding.Definition.Id, binding.Definition.Version, surfaceRevisionId, modelId, solverPolicy);
        return (new BoundVolSurface(anchorRef, normalizedProduct.Code, modelId, solverPolicy, valuationAt, result, inputIds, inputsRevised)
        { TransportWingRule = transportWingRule }, pin);
    }

    private async Task<DateTimeOffset> Deadline(NpgsqlConnection c, bool writing, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT security.vol_surface_binding_authority($1,$2)", Catalog, writing);
        return new((DateTime)(await q.ExecuteScalarAsync(ct))!);
    }

    internal async Task<object> Setup(NpgsqlConnection c, PreviewSession session, InputFrame frame, VolSurfaceBindingSetupRequest request, CancellationToken ct)
    {
        var pin = session.MarketContext is { } historical ? PinnedContext.Retained(historical, frame) : PinnedContext.Current(frame);
        await pin.Bind(c, Catalog, ct);
        var known = pin.Context ?? await SelectedClose.Capture(c, database, frame, ct);
        ImmutableArray<VolSurfaceBindingState> states;
        if (request.Products.IsDefaultOrEmpty)
        {
            _ = await Deadline(c, false, ct);
            states = [];
        }
        else
        {
            states = await Read(c, session, new(known, frame.At, request.Products), ct);
        }
        return new
        {
            context = known,
            asOf = frame.At,
            states,
            canEdit = session.MarketContext is null && await PreviewDatabase.HasPermission(c, "SealMarketDefinitions", ct)
        };
    }

    private async Task<ScheduleContext> Context(NpgsqlConnection c, PreviewSession? session, ScheduleContext selected,
        DateTimeOffset at, ImmutableArray<VolSurfaceProductRef> products, bool writing, DateTimeOffset until, CancellationToken ct)
    {
        if (products.IsDefaultOrEmpty || products.Length > 4096 || products.Any(p => p is null))
            throw new MarketDataException("vol_surface_binding_product", "Select the exact listed option products whose bindings to read.");
        var normalized = products.Select(NormalizeProduct).ToImmutableArray();
        if (writing && session?.MarketContext is not null)
            throw new MarketDataException("historical_read_only", "Record a product surface binding from a working view.");
        var known = await new KnowledgeResolver(Catalog).Resolve(c, selected, ct);
        if (session?.MarketContext is { } historical && historical.ContextId != known.ContextId)
            throw new MarketDataException("vol_surface_binding_context", "Use the selected historical context.");
        if (session?.MarketContext is not null) await known.ReadCut!.Bind(c, Catalog, known, ct);
        else if (writing) await known.ReadCut!.RegisterWriteSource(c, known, ct);
        var admission = new VolSurfaceBindingAdmission(Catalog, known.ContextId!.Value, at, normalized, writing, until);
        await admission.RequireCommit(c, ct);
        database.RegisterCommitAdmission(c, admission);
        return known;
    }

    internal async Task<ImmutableArray<VolSurfaceBindingState>> Read(NpgsqlConnection c, PreviewSession? session,
        VolSurfaceBindingReadRequest request, CancellationToken ct)
    {
        var until = await Deadline(c, false, ct);
        var known = await Context(c, session, request.Context, request.AsOf, request.Products, false, until, ct);
        return await ReadActive(c, Catalog, known.ContextId!.Value, request.AsOf, request.Products, ct);
    }

    internal async Task<JsonElement> History(NpgsqlConnection c, PreviewSession session,
        VolSurfaceBindingHistoryRequest request, CancellationToken ct)
    {
        var until = await Deadline(c, false, ct);
        var product = NormalizeProduct(request.Product);
        var known = await Context(c, session, request.Context, request.AsOf, [product], false, until, ct);
        return await Result(c, "SELECT security.vol_surface_binding_history($1,$2,$3,$4::jsonb,$5,$6)::text", ct,
            Catalog, known.ContextId!.Value, request.AsOf, Body(product), request.Offset, request.Limit);
    }

    internal async Task<JsonElement> Record(NpgsqlConnection c, PreviewSession session,
        VolSurfaceBindingRecordRequest request, CancellationToken ct)
    {
        var command = NormalizeCommand(request.Command);
        var until = await Deadline(c, true, ct);
        var status = await Result(c, "SELECT security.vol_surface_binding_status($1,$2)::text", ct, Catalog, command.RequestId);
        var selected = request.Context;
        var at = request.AsOf;
        if (status.Text("state") == "recorded")
        {
            selected = await status.GetProperty("sourceInputs").Deserialize<ReadInputCoordinates>(Json)!.Resolve(c, Catalog, ct);
            at = status.Instant("asOf");
        }
        var known = await Context(c, session, selected, at, [command.Product], true, until, ct);
        return await Result(c, "SELECT security.record_vol_surface_binding($1,$2,$3,$4::jsonb)::text", ct,
            Catalog, known.ContextId!.Value, at, Body(command));
    }

    internal async Task<JsonElement> Status(NpgsqlConnection c, PreviewSession session,
        VolSurfaceBindingStatusRequest request, CancellationToken ct)
    {
        if (request.RequestId == Guid.Empty)
            throw new MarketDataException("vol_surface_binding_input", "State the original request identity.");
        _ = await Deadline(c, true, ct);
        return await Result(c, "SELECT security.vol_surface_binding_status($1,$2)::text", ct, Catalog, request.RequestId);
    }

    internal static bool RefusalCode(string code) => code.StartsWith("vol_surface_binding", StringComparison.Ordinal)
        || code.StartsWith("vol_dynamics", StringComparison.Ordinal)
        || code is "vol_surface_missing" or "vol_surface_solver_policy" or "vol_surface_stale" or "vol_surface_shock_policy";

    internal static string Refusal(string code) => code switch
    {
        "vol_surface_binding_denied" => "Current market authority does not permit this volatility surface binding operation.",
        "vol_surface_binding_source" => "Select a published volatility surface definition for this exact option product that is visible and known at the selected cutoff.",
        "vol_surface_binding_context" => "Select the certified business instant and knowledge cutoff for this volatility surface binding.",
        "vol_surface_binding_product" => "Select an exact listed futures option product visible at this context.",
        "vol_surface_binding_missing" => "A held option product has no certified volatility surface binding active at this close.",
        "vol_surface_binding_stale" => "Reload the product's current volatility surface binding revision before proceeding.",
        "vol_surface_binding_request_conflict" => "This request identity already recorded another volatility surface binding command.",
        "vol_surface_binding_time" => "A volatility surface binding revision cannot take effect before the revision it follows.",
        "vol_surface_missing" => "No fitted volatility surface exists for a held option product's bound definition at this close.",
        "vol_surface_solver_policy" => "The bound volatility surface's solver policy does not match the selected option valuation policy.",
        "vol_surface_stale" => "The bound volatility surface is stale because its market inputs were revised or differ from this close.",
        "vol_surface_shock_policy" => "Volatility surface shocks and stresses require the vol_surface_bound_v1 futures-option scenario policy.",
        "vol_dynamics" => "Select a supported option volatility dynamics model (sticky_strike_v1 or sticky_moneyness_model_v1).",
        "vol_dynamics_policy" => "Option volatility dynamics require the vol_surface_bound_v1 futures-option scenario policy and a supported sensitivity, joint, or trading P&L calculation.",
        "vol_dynamics_wing_rule_missing" => "Sticky-moneyness dynamics require an explicit transport wing rule on the bound volatility surface definition.",
        "vol_dynamics_unfitted" => "Sticky-moneyness dynamics require every held option expiry on the bound volatility surface to be fitted (gap expiries are refused).",
        "vol_dynamics_wing_refused" => "A futures price move pushed a held option strike outside the bound volatility surface's fitted strike range under the 'refuse' wing rule.",
        "vol_dynamics_nonpositive" => "Sticky-moneyness smile continuation produced a non-positive volatility under the shocked futures price.",
        _ => "State the exact listed option product, published volatility surface definition version, expected revision, effective instant and reason."
    };
}
