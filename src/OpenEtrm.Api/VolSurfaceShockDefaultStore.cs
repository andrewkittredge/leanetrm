using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultSetupRequest(Guid SnapshotId, ImmutableArray<VolSurfaceShockOwner> Owners);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultReadRequest(ScheduleContext Context, DateTimeOffset AsOf, ImmutableArray<VolSurfaceShockOwner> Owners);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultHistoryRequest(ScheduleContext Context, DateTimeOffset AsOf, VolSurfaceShockOwner Owner, int Offset, int Limit);

/// <summary>A dated revision of a published surface definition's default volatility shock.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultCommand(Guid RequestId, VolSurfaceShockOwner Owner, int ExpectedRevision, VolSurfaceShockDefault Default,
    DateTimeOffset? EffectiveAt, string Reason);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultRecordRequest(ScheduleContext Context, DateTimeOffset AsOf, VolSurfaceShockDefaultCommand Command);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceShockDefaultStatusRequest(Guid RequestId);

public sealed record VolSurfaceShockDefaultRevision(Guid Id, VolSurfaceShockOwner Owner, int Revision, Guid? PreviousId, VolSurfaceShockDefault Default,
    DateTimeOffset? EffectiveAt, DateTimeOffset KnownAt, string Reason);

public sealed record VolSurfaceShockDefaultState(VolSurfaceShockOwner Stated, VolSurfaceShockOwner Owner, string Status,
    VolSurfaceShockDefaultRevision? Selected, int HeadRevision);

internal sealed record VolSurfaceShockDefaultAdmission(Guid Catalog, Guid Context, DateTimeOffset AsOf, ImmutableArray<VolSurfaceShockOwner> Owners,
    bool Writing, DateTimeOffset Until) : ICommitAdmission
{
    public async Task RequireCommit(NpgsqlConnection c, CancellationToken ct)
    {
        foreach (var owner in Owners)
        {
            await using var q = ScheduleStore.Command(c, "SELECT security.require_vol_surface_shock_default_commit($1,$2,$3,$4::jsonb,$5,$6)",
                Catalog, Context, AsOf, JsonSerializer.Serialize(owner, VolSurfaceShockDefaultStore.Json), Writing, Until);
            await q.ExecuteNonQueryAsync(ct);
        }
    }
}

/// <summary>D512: reads and records dated default volatility shocks owned by published surface definitions without ReadTrades.</summary>
internal sealed class VolSurfaceShockDefaultStore(PreviewDatabase database)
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
        var routes = api.MapGroup("/vol-surface-shock-defaults");
        var store = new VolSurfaceShockDefaultStore(database);
        void Post<TRequest, TResponse>(string route, Func<NpgsqlConnection, PreviewSession, TRequest, CancellationToken, Task<TResponse>> action)
            where TRequest : class
        {
            Task<IResult> Handle(HttpContext http) => locked(http, async session =>
            {
                var body = await http.Request.ReadFromJsonAsync<TRequest>(Json, http.RequestAborted)
                    ?? throw new JsonException("Supply the volatility surface shock default request.");
                var result = await database.WithIdentity(profile(session), null, (c, ct) => action(c, session, body, ct), http.RequestAborted);
                return Results.Ok(result);
            });
            routes.MapPost(route, (Func<HttpContext, Task<IResult>>)Handle);
        }
        Post<VolSurfaceShockDefaultSetupRequest, object>("/setup", (c, s, r, ct) => store.Setup(c, s, frame(s, r.SnapshotId), r, ct));
        Post<VolSurfaceShockDefaultReadRequest, ImmutableArray<VolSurfaceShockDefaultState>>("/read", store.Read);
        Post<VolSurfaceShockDefaultHistoryRequest, JsonElement>("/history", store.History);
        Post<VolSurfaceShockDefaultRecordRequest, JsonElement>("/record", store.Record);
        Post<VolSurfaceShockDefaultStatusRequest, JsonElement>("/status", store.Status);
    }

    internal static VolSurfaceShockDefaultCommand NormalizeCommand(VolSurfaceShockDefaultCommand? command)
    {
        if (command is null || command.RequestId == Guid.Empty || command.ExpectedRevision < 0 || command.Owner is null || command.Default is null ||
            string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500)
            throw new MarketDataException("vol_surface_shock_default_input", "State the request identity, the expected revision, the default shock and a reason.");
        command.Owner.RequireValid();
        var stated = command.Default.Normalize();
        return command with { Default = stated, Reason = command.Reason.Trim() };
    }

    internal static async Task<ImmutableArray<VolSurfaceShockDefaultState>> ReadActive(NpgsqlConnection c, Guid catalog, Guid contextId,
        DateTimeOffset asOf, ImmutableArray<VolSurfaceShockOwner> owners, CancellationToken ct)
    {
        if (owners.IsDefaultOrEmpty) return [];
        foreach (var owner in owners) owner.RequireValid();
        var rows = await Result(c, "SELECT security.read_vol_surface_shock_defaults($1,$2,$3,$4::jsonb)::text", ct,
            catalog, contextId, asOf, Body(owners));
        return rows.Deserialize<ImmutableArray<VolSurfaceShockDefaultState>>(Json);
    }

    private async Task<DateTimeOffset> Deadline(NpgsqlConnection c, bool writing, CancellationToken ct)
    {
        await using var q = ScheduleStore.Command(c, "SELECT security.vol_surface_shock_default_authority($1,$2)", Catalog, writing);
        return new((DateTime)(await q.ExecuteScalarAsync(ct))!);
    }

    internal async Task<object> Setup(NpgsqlConnection c, PreviewSession session, InputFrame frame, VolSurfaceShockDefaultSetupRequest request, CancellationToken ct)
    {
        var pin = session.MarketContext is { } historical ? PinnedContext.Retained(historical, frame) : PinnedContext.Current(frame);
        await pin.Bind(c, Catalog, ct);
        var known = pin.Context ?? await SelectedClose.Capture(c, database, frame, ct);
        ImmutableArray<VolSurfaceShockDefaultState> states;
        if (request.Owners.IsDefaultOrEmpty)
        {
            _ = await Deadline(c, false, ct);
            states = [];
        }
        else
        {
            states = await Read(c, session, new(known, frame.At, request.Owners), ct);
        }
        return new
        {
            context = known,
            asOf = frame.At,
            states,
            canEdit = session.MarketContext is null && await PreviewDatabase.HasPermission(c, "SealMarketDefinitions", ct),
            bases = VolSurfaceShockDefault.SupportedBases
        };
    }

    private async Task<ScheduleContext> Context(NpgsqlConnection c, PreviewSession? session, ScheduleContext selected,
        DateTimeOffset at, ImmutableArray<VolSurfaceShockOwner> owners, bool writing, DateTimeOffset until, CancellationToken ct)
    {
        if (owners.IsDefaultOrEmpty || owners.Length > 4096 || owners.Any(o => o is null))
            throw new MarketDataException("vol_surface_shock_owner", "Select the exact published surface definitions whose defaults to read.");
        foreach (var owner in owners) owner.RequireValid();
        if (writing && session?.MarketContext is not null)
            throw new MarketDataException("historical_read_only", "Record a default volatility shock from a working view.");
        var known = await new KnowledgeResolver(Catalog).Resolve(c, selected, ct);
        if (session?.MarketContext is { } historical && historical.ContextId != known.ContextId)
            throw new MarketDataException("vol_surface_shock_default_context", "Use the selected historical context.");
        if (session?.MarketContext is not null) await known.ReadCut!.Bind(c, Catalog, known, ct);
        else if (writing) await known.ReadCut!.RegisterWriteSource(c, known, ct);
        var admission = new VolSurfaceShockDefaultAdmission(Catalog, known.ContextId!.Value, at, owners, writing, until);
        await admission.RequireCommit(c, ct);
        database.RegisterCommitAdmission(c, admission);
        return known;
    }

    internal async Task<ImmutableArray<VolSurfaceShockDefaultState>> Read(NpgsqlConnection c, PreviewSession? session,
        VolSurfaceShockDefaultReadRequest request, CancellationToken ct)
    {
        var until = await Deadline(c, false, ct);
        var known = await Context(c, session, request.Context, request.AsOf, request.Owners, false, until, ct);
        return await ReadActive(c, Catalog, known.ContextId!.Value, request.AsOf, request.Owners, ct);
    }

    internal async Task<JsonElement> History(NpgsqlConnection c, PreviewSession session,
        VolSurfaceShockDefaultHistoryRequest request, CancellationToken ct)
    {
        var until = await Deadline(c, false, ct);
        var known = await Context(c, session, request.Context, request.AsOf, [request.Owner], false, until, ct);
        return await Result(c, "SELECT security.vol_surface_shock_default_history($1,$2,$3,$4::jsonb,$5,$6)::text", ct,
            Catalog, known.ContextId!.Value, request.AsOf, Body(request.Owner), request.Offset, request.Limit);
    }

    internal async Task<JsonElement> Record(NpgsqlConnection c, PreviewSession session,
        VolSurfaceShockDefaultRecordRequest request, CancellationToken ct)
    {
        var command = NormalizeCommand(request.Command);
        var until = await Deadline(c, true, ct);
        var status = await Result(c, "SELECT security.vol_surface_shock_default_status($1,$2)::text", ct, Catalog, command.RequestId);
        var selected = request.Context;
        var at = request.AsOf;
        if (status.Text("state") == "recorded")
        {
            selected = await status.GetProperty("sourceInputs").Deserialize<ReadInputCoordinates>(Json)!.Resolve(c, Catalog, ct);
            at = status.Instant("asOf");
        }
        var known = await Context(c, session, selected, at, [command.Owner], true, until, ct);
        return await Result(c, "SELECT security.record_vol_surface_shock_default($1,$2,$3,$4::jsonb)::text", ct,
            Catalog, known.ContextId!.Value, at, Body(command));
    }

    internal async Task<JsonElement> Status(NpgsqlConnection c, PreviewSession session,
        VolSurfaceShockDefaultStatusRequest request, CancellationToken ct)
    {
        if (request.RequestId == Guid.Empty)
            throw new MarketDataException("vol_surface_shock_default_input", "State the original request identity.");
        _ = await Deadline(c, true, ct);
        return await Result(c, "SELECT security.vol_surface_shock_default_status($1,$2)::text", ct, Catalog, request.RequestId);
    }

    internal static string Refusal(string code) => code switch
    {
        "vol_surface_shock_default_denied" => "Current market authority does not permit this for the selected volatility surface definition.",
        "vol_surface_shock_default_source" => "Select a published volatility surface definition that is visible and known at the selected cutoff.",
        "vol_surface_shock_default_context" => "Select the certified business instant and knowledge cutoff for this volatility surface definition.",
        "vol_surface_shock_default_owner" or "vol_surface_shock_owner" => "Select the exact published volatility surface definition version.",
        "vol_surface_shock_default_stale" => "Reload the surface definition's current default volatility shock revision before proceeding.",
        "vol_surface_shock_default_request_conflict" => "This request identity already recorded another volatility shock default command.",
        "vol_surface_shock_default_time" => "A default volatility shock revision cannot take effect before the revision it follows.",
        "vol_surface_shock_default_required" => "Publish a volatility surface definition with its required default volatility shock.",
        "vol_surface_shock_default_publication" => "This surface definition version was already published with another default shock; record a dated revision instead.",
        "vol_surface_shock_default_mismatch" => "The fit's volatility bump and basis must match the surface definition's active default volatility shock.",
        _ => "State an absolute (0 < amount < 1) or relative (0 < amount < 0.5) volatility shock with an exact half step, an effective instant and a reason."
    };
}
