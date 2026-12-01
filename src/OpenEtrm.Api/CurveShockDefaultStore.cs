using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultSetupRequest(Guid SnapshotId,ImmutableArray<CurveShockOwner> Owners);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultReadRequest(ScheduleContext Context,DateTimeOffset AsOf,ImmutableArray<CurveShockOwner> Owners);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultHistoryRequest(ScheduleContext Context,DateTimeOffset AsOf,CurveShockOwner Owner,int Offset,int Limit);
/// <summary>A revision of an owner's default. A null <see cref="EffectiveAt"/> applies from the owner's start, which only a
/// first revision, or one following revisions that all do, may state.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultCommand(Guid RequestId,CurveShockOwner Owner,int ExpectedRevision,CurveShockDefault Default,
    DateTimeOffset? EffectiveAt,string Reason);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultRecordRequest(ScheduleContext Context,DateTimeOffset AsOf,CurveShockDefaultCommand Command);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockDefaultStatusRequest(Guid RequestId);
/// <summary>D504: a first default, in trading ticks from each curve's start, for each stated curve that has never stated one.
/// Without <see cref="Record"/> it only says which curves it would record; with it, it records them all or none.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CurveShockFirstDefaultsRequest(Guid RequestId,Guid SnapshotId,ImmutableArray<CurveShockOwner> Owners,int Ticks,string Reason,bool Record);
public sealed record CurveShockOwnerLabel(CurveShockOwner Owner,string Label);

public sealed record CurveShockDefaultRevision(Guid Id,CurveShockOwner Owner,int Revision,Guid? PreviousId,CurveShockDefault Default,
    DateTimeOffset? EffectiveAt,DateTimeOffset KnownAt,string Reason);
/// <summary>An owner's default in force at the read's instant and cutoff. <see cref="Stated"/> is the owner as asked for;
/// <see cref="Owner"/> is the one that holds the default, which differs for a seeded curve materialized from a definition.</summary>
public sealed record CurveShockDefaultState(CurveShockOwner Stated,CurveShockOwner Owner,string Status,CurveShockDefaultRevision? Selected,int HeadRevision);

internal sealed record CurveShockDefaultAdmission(Guid Catalog,Guid Context,DateTimeOffset AsOf,ImmutableArray<CurveShockOwner> Owners,
    bool Writing,DateTimeOffset Until):ICommitAdmission
{
    public async Task RequireCommit(NpgsqlConnection c,CancellationToken ct)
    {
        foreach(var owner in Owners)
        {
            await using var q=ScheduleStore.Command(c,"SELECT security.require_curve_shock_default_commit($1,$2,$3,$4::jsonb,$5,$6)",
                Catalog,Context,AsOf,JsonSerializer.Serialize(owner,CurveShockDefaultStore.Json),Writing,Until);
            await q.ExecuteNonQueryAsync(ct);
        }
    }
}

/// <summary>D502: reads and records curve-owned default price shocks at an explicit business instant and knowledge cutoff.</summary>
internal sealed class CurveShockDefaultStore(PreviewDatabase database)
{
    internal static readonly JsonSerializerOptions Json=CurveMarkEditorEndpoints.Json;
    private Guid Catalog=>database.Manifest.CatalogId;
    private static string Body<T>(T value)=>JsonSerializer.Serialize(value,Json);
    private static Task<JsonElement> Result(NpgsqlConnection c,string sql,CancellationToken ct,params object[] values)=>
        LifecycleNative.Read(c,sql,ct,values);

    internal static void Map(RouteGroupBuilder api,PreviewDatabase database,
        Func<HttpContext,Func<PreviewSession,Task<IResult>>,Task<IResult>> locked,Func<PreviewSession,string> profile,
        Func<PreviewSession,Guid,InputFrame> frame)
    {
        var routes=api.MapGroup("/curve-shock-defaults");var store=new CurveShockDefaultStore(database);
        void Post<TRequest,TResponse>(string route,Func<NpgsqlConnection,PreviewSession,TRequest,CancellationToken,Task<TResponse>> action)
            where TRequest:class
        {
            Task<IResult> Handle(HttpContext http)=>locked(http,async session=>
            {
                var body=await http.Request.ReadFromJsonAsync<TRequest>(Json,http.RequestAborted)
                    ??throw new JsonException("Supply the curve shock default request.");
                var result=await database.WithIdentity(profile(session),null,(c,ct)=>action(c,session,body,ct),http.RequestAborted);
                return Results.Ok(result);
            });
            routes.MapPost(route,(Func<HttpContext,Task<IResult>>)Handle);
        }
        Post<CurveShockDefaultSetupRequest,object>("/setup",(c,s,r,ct)=>store.Setup(c,s,frame(s,r.SnapshotId),r,ct));
        Post<CurveShockDefaultReadRequest,ImmutableArray<CurveShockDefaultState>>("/read",store.Read);
        Post<CurveShockDefaultHistoryRequest,JsonElement>("/history",store.History);
        Post<CurveShockDefaultRecordRequest,JsonElement>("/record",store.Record);
        Post<CurveShockDefaultStatusRequest,JsonElement>("/status",store.Status);
        Post<CurveShockFirstDefaultsRequest,object>("/record-first",(c,s,r,ct)=>store.RecordFirst(c,s,frame(s,r.SnapshotId),r,ct));
    }

    private async Task<DateTimeOffset> Deadline(NpgsqlConnection c,bool writing,CancellationToken ct)
    {
        await using var q=ScheduleStore.Command(c,"SELECT security.curve_shock_default_authority($1,$2)",Catalog,writing);
        return new((DateTime)(await q.ExecuteScalarAsync(ct))!);
    }

    // The owners' defaults at the selected close, and whether this session may record revisions.
    internal async Task<object> Setup(NpgsqlConnection c,PreviewSession session,InputFrame frame,CurveShockDefaultSetupRequest request,CancellationToken ct)
    {
        var (known,states)=await Opened(c,session,frame,request.Owners,ct);
        return new{context=known,asOf=frame.At,states,
            canEdit=session.MarketContext is null&&await PreviewDatabase.HasPermission(c,"SealMarketDefinitions",ct),
            bases=new[]{CurveShockDefault.Absolute,CurveShockDefault.TradingTicks},maximumTicks=CurveShockDefault.MaximumTicks};
    }

    // The selected close's context, retained for a historical view or captured now, and the owners' defaults there.
    private async Task<(ScheduleContext Context,ImmutableArray<CurveShockDefaultState> States)> Opened(NpgsqlConnection c,PreviewSession session,
        InputFrame frame,ImmutableArray<CurveShockOwner> owners,CancellationToken ct)
    {
        var pin=session.MarketContext is {} historical?PinnedContext.Retained(historical,frame):PinnedContext.Current(frame);
        await pin.Bind(c,Catalog,ct);
        var known=pin.Context??await SelectedClose.Capture(c,database,frame,ct);
        return (known,await Read(c,session,new(known,frame.At,owners),ct));
    }

    private async Task<ScheduleContext> Context(NpgsqlConnection c,PreviewSession? session,ScheduleContext selected,
        DateTimeOffset at,ImmutableArray<CurveShockOwner> owners,bool writing,DateTimeOffset until,CancellationToken ct)
    {
        if(owners.IsDefaultOrEmpty||owners.Length>4096||owners.Any(o=>o is null))
            throw new MarketDataException("curve_shock_owner","Select the exact curves whose defaults to read.");
        if(writing&&session?.MarketContext is not null)
            throw new MarketDataException("historical_read_only","Record a default from a working view.");
        var known=await new KnowledgeResolver(Catalog).Resolve(c,selected,ct);
        if(session?.MarketContext is {} historical&&historical.ContextId!=known.ContextId)
            throw new MarketDataException("curve_shock_default_context","Use the selected historical context.");
        if(session?.MarketContext is not null)await known.ReadCut!.Bind(c,Catalog,known,ct);
        else if(writing)await known.ReadCut!.RegisterWriteSource(c,known,ct);
        var admission=new CurveShockDefaultAdmission(Catalog,known.ContextId!.Value,at,owners,writing,until);
        await admission.RequireCommit(c,ct);database.RegisterCommitAdmission(c,admission);
        return known;
    }

    internal async Task<ImmutableArray<CurveShockDefaultState>> Read(NpgsqlConnection c,PreviewSession? session,CurveShockDefaultReadRequest request,CancellationToken ct)
    {
        var until=await Deadline(c,false,ct);
        var known=await Context(c,session,request.Context,request.AsOf,request.Owners,false,until,ct);
        var rows=await Result(c,"SELECT security.read_curve_shock_defaults($1,$2,$3,$4::jsonb)::text",ct,
            Catalog,known.ContextId!.Value,request.AsOf,Body(request.Owners));
        return rows.Deserialize<ImmutableArray<CurveShockDefaultState>>(Json);
    }

    internal async Task<JsonElement> History(NpgsqlConnection c,PreviewSession session,CurveShockDefaultHistoryRequest request,CancellationToken ct)
    {
        var until=await Deadline(c,false,ct);
        var known=await Context(c,session,request.Context,request.AsOf,[request.Owner],false,until,ct);
        return await Result(c,"SELECT security.curve_shock_default_history($1,$2,$3,$4::jsonb,$5,$6)::text",ct,
            Catalog,known.ContextId!.Value,request.AsOf,Body(request.Owner),request.Offset,request.Limit);
    }

    private static CurveShockDefaultCommand Normalize(CurveShockDefaultCommand command)
    {
        if(command.RequestId==Guid.Empty||command.ExpectedRevision<0||command.Owner is null||command.Default is null||
            string.IsNullOrWhiteSpace(command.Reason)||command.Reason.Trim().Length>500)
            throw new MarketDataException("curve_shock_default_input","State the request identity, the expected revision, the default and a reason.");
        var stated=command.Default.Normalize();
        if(command.Owner is CustomCurveShockOwner&&stated.Basis!=CurveShockDefault.Absolute)
            throw new MarketDataException("curve_shock_default","A custom curve's output has no trading tick; state an absolute amount.");
        return command with{Default=stated,Reason=command.Reason.Trim()};
    }

    internal async Task<JsonElement> Record(NpgsqlConnection c,PreviewSession session,CurveShockDefaultRecordRequest request,CancellationToken ct)
    {
        var command=Normalize(request.Command);var until=await Deadline(c,true,ct);
        var status=await Result(c,"SELECT security.curve_shock_default_status($1,$2)::text",ct,Catalog,command.RequestId);
        var selected=request.Context;var at=request.AsOf;
        if(status.Text("state")=="recorded")
        {
            // A retry re-resolves its original certified inputs, even after the page's read expired.
            selected=await status.GetProperty("sourceInputs").Deserialize<ReadInputCoordinates>(Json)!.Resolve(c,Catalog,ct);
            at=status.Instant("asOf");
        }
        var known=await Context(c,session,selected,at,[command.Owner],true,until,ct);
        return await Result(c,"SELECT security.record_curve_shock_default($1,$2,$3,$4::jsonb)::text",ct,
            Catalog,known.ContextId!.Value,at,Body(command));
    }

    internal async Task<JsonElement> Status(NpgsqlConnection c,PreviewSession session,CurveShockDefaultStatusRequest request,CancellationToken ct)
    {
        if(request.RequestId==Guid.Empty)throw new MarketDataException("curve_shock_default_input","State the original request identity.");
        _=await Deadline(c,true,ct);
        return await Result(c,"SELECT security.curve_shock_default_status($1,$2)::text",ct,Catalog,request.RequestId);
    }

    /// <summary>
    /// D504: records, in one transaction, a first default of <c>Ticks</c> trading ticks from each curve's start for every stated curve
    /// with no revision. A curve with revisions keeps its history; a custom curve needs an amount and is only named. Each curve's command
    /// takes an identity derived from the request's, so a retry returns the first outcome and a changed retry conflicts.
    /// </summary>
    internal async Task<object> RecordFirst(NpgsqlConnection c,PreviewSession session,InputFrame frame,CurveShockFirstDefaultsRequest request,CancellationToken ct)
    {
        if(request.RequestId==Guid.Empty||request.Owners.IsDefaultOrEmpty||request.Owners.Length>4096||request.Owners.Any(o=>o is null)||
            request.Owners.Distinct().Count()!=request.Owners.Length||request.Ticks is <1 or >CurveShockDefault.MaximumTicks||
            string.IsNullOrWhiteSpace(request.Reason)||request.Reason.Trim().Length>500)
            throw new MarketDataException("curve_shock_default_input","State the request identity, distinct curves, 1 to 1000 trading ticks and a reason.");
        _=await Deadline(c,true,ct);
        var (context,states)=await Opened(c,session,frame,request.Owners,ct);var at=frame.At;
        var stated=new CurveShockDefault(CurveShockDefault.TradingTicks,null,request.Ticks);var reason=request.Reason.Trim();
        var first=new List<CurveShockOwner>();var recorded=new List<CurveShockOwner>();var kept=new List<CurveShockOwner>();var custom=new List<CurveShockOwner>();
        foreach(var state in states.DistinctBy(s=>s.Owner))
        {
            if(state.Owner is CustomCurveShockOwner){custom.Add(state.Owner);continue;}
            var status=await Result(c,"SELECT security.curve_shock_default_status($1,$2)::text",ct,Catalog,Operation(request.RequestId,state.Owner));
            if(status.Text("state")!="recorded"){(state.HeadRevision==0?first:kept).Add(state.Owner);continue;}
            // This request already recorded the curve. The owner, revision and start are fixed by the derived identity; a preview that
            // changes the ticks or reason conflicts, as recording it would.
            var prior=status.GetProperty("command");
            if(!request.Record&&(prior.GetProperty("default").GetProperty("ticks").GetInt32()!=request.Ticks||prior.Text("reason")!=reason))
                throw new MarketDataException("curve_shock_default_request_conflict",Refusal("curve_shock_default_request_conflict"));
            recorded.Add(state.Owner);
        }
        // All or none: a request that recorded curves would have recorded every curve it stated with no revision then.
        if(recorded.Count>0&&first.Count>0)
            throw new MarketDataException("curve_shock_default_request_conflict",Refusal("curve_shock_default_request_conflict"));
        if(request.Record)
        {
            // A curve this request already recorded is replayed: the database returns its first outcome, or refuses a changed command.
            foreach(var owner in recorded.Concat(first))
                await Record(c,session,new(context,at,new(Operation(request.RequestId,owner),owner,0,stated,null,reason)),ct);
            recorded.AddRange(first);first.Clear();
        }
        return new{requestId=request.RequestId,ticks=request.Ticks,recorded=await Labels(c,request.Record?recorded:[],ct),
            wouldRecord=await Labels(c,request.Record?[]:[..recorded,..first],ct),keptWithRevisions=await Labels(c,kept,ct),customNeedingAmount=await Labels(c,custom,ct)};
    }
    private static Guid Operation(Guid request,CurveShockOwner owner)=>AgentTools.NameUuid(request,"curve-shock-first-default:"+Body(owner));
    // Each curve by its code, and a definition or custom-curve version by its code and version.
    private async Task<ImmutableArray<CurveShockOwnerLabel>> Labels(NpgsqlConnection c,IEnumerable<CurveShockOwner> owners,CancellationToken ct)
    {
        var labels=ImmutableArray.CreateBuilder<CurveShockOwnerLabel>();
        foreach(var owner in owners)
        {
            var label=owner switch
            {
                NativeCurveShockOwner n=>n.Curve.Code,
                DefinedCurveShockOwner d=>await Code(c,"SELECT code FROM market_data.curve_definitions WHERE(catalog_id,id)=($1,$2)",d.CatalogId,d.DefinitionId,ct)+$" · version {d.Version}",
                CustomCurveShockOwner u=>await Code(c,"SELECT code FROM market_data.custom_curves WHERE(catalog_id,id)=($1,$2)",u.CatalogId,u.CurveId,ct)+$" · version {u.Version}",
                _=>throw new MarketDataException("curve_shock_owner","Select the exact curve.")
            };
            labels.Add(new(owner,label));
        }
        return labels.ToImmutable();
    }
    private static async Task<string> Code(NpgsqlConnection c,string sql,Guid catalog,Guid id,CancellationToken ct)
    {
        await using var q=ScheduleStore.Command(c,sql,catalog,id);
        return await q.ExecuteScalarAsync(ct) as string??throw new MarketDataException("curve_shock_default_source","Select a published curve that is visible at the selected cutoff.");
    }

    /// <summary>Records the first default of a version the calling transaction has just published.</summary>
    internal static async Task PublishInitial(NpgsqlConnection c,Guid catalog,CurveShockOwner owner,CurveShockDefault stated,Guid request,CancellationToken ct)
    {
        await using var q=ScheduleStore.Command(c,"SELECT security.publish_curve_shock_default($1,$2::jsonb,$3::jsonb,$4)",
            catalog,Body(owner),Body(stated),AgentTools.NameUuid(request,"curve-shock-default"));
        await q.ExecuteNonQueryAsync(ct);
    }

    internal static string Refusal(string code)=>code switch
    {
        "curve_shock_default_denied"=>"Current market authority does not permit this for the selected curve.",
        "curve_shock_default_source"=>"Select a published curve that is visible and known at the selected cutoff.",
        "curve_shock_default_context"=>"Select the certified business instant and knowledge cutoff for this curve.",
        "curve_shock_default_owner" or "curve_shock_owner"=>"Select the exact curve, curve-definition version or custom-curve version.",
        "curve_shock_default_stale"=>"Reload the curve's current default revision before recording a different one.",
        "curve_shock_default_request_conflict"=>"This request identity already recorded another command.",
        "curve_shock_default_time"=>"A revision cannot take effect before the revision it follows.",
        "curve_shock_default_required"=>"Publish a futures or forward curve definition, or a custom curve, with its default price shock.",
        "curve_shock_default_publication"=>"This version was already published with another default, or before defaults existed; record a revision instead.",
        _=>"State an absolute amount above zero with an exact half step, or 1 to 1000 trading ticks, an effective instant and a reason."
    };
}
