using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

/// <summary>A job to queue: its request identity and request, and the run it is a part of when the run is made in parts (D222).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubmitPortfolioRiskJob(Guid RequestId,PortfolioRiskRequest Request,RiskJobRun? Run=null);

/// <summary>
/// The run a queued part belongs to: the run's identity, which part this is and how many parts the run has. The job's retained
/// frame keeps it, and the store keeps every part of a run at one retained context, with one part count, and each part once.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record RiskJobRun(Guid Id,int Part,int Parts)
{
    /// <summary>The most parts a run takes: a holdings request's shocks to a part, and in all the most a books-detail request takes.</summary>
    public const int MaxParts=PortfolioRiskPreview.MaxBooksBumps/PortfolioRiskPreview.MaxHoldingsBumps;
}

public static class RiskJobs
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    { Converters = { new ExactDecimalJsonConverter(),new TimedCashSourceEvidenceConverter(),new GasHoldingSourceEvidenceConverter() } };
    // A worker must execute the same managed implementation admitted by the API.
    // Rolling out different binaries never silently changes an already queued run.
    private static readonly Lazy<string> engine = new(() =>
    {
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach(var assembly in new[]{typeof(RiskJobs).Assembly,typeof(MarketSnapshot).Assembly,
            typeof(OpenEtrm.Shared.Temporal.TemporalException).Assembly,typeof(OpenEtrm.Rates.RateCurveDefinition).Assembly}
            .Distinct().OrderBy(a=>a.GetName().Name,StringComparer.Ordinal))
            hash.AppendData(File.ReadAllBytes(assembly.Location));
        return "risk_job_v1:"+Convert.ToHexStringLower(hash.GetHashAndReset());
    });
    internal static string EngineVersion=>engine.Value;

    public static async Task<object> Submit(NpgsqlConnection connection,PreviewManifest manifest,PortfolioRiskPreview calculator,
        PreviewData data,InputFrame frame,SubmitPortfolioRiskJob body,CancellationToken ct)
    {
        if(body.RequestId==Guid.Empty||body.Request?.Context is not {KnowledgeMode:"retained",ContextId:{} contextId})
            throw new MarketDataException("risk_job_context","Queue an exact retained financial context with a stable request identity.");
        var run=body.Run is {} part?RunFrame(part):null;
        if((body.Request.Joint is not null||body.Request.Parametric is not null||body.Request.Historical is not null||body.Request.MonteCarlo is not null||body.Request.Economic is not null)&&run is not null)throw new MarketDataException("risk_job_run","A joint or statistical request is one complete job; independent sensitivity parts do not combine complete results.");
        var prepared=await calculator.Prepare(connection,data,frame,body.Request,ct,retainedReport:true);
        CloseBookRiskJobs.RequirePowerWorkerEvidence(prepared.Portfolio);
        var request=prepared.Request with {BookIds=prepared.BookIds,PortfolioIds=[],
            Detail=prepared.Detail==OpenEtrm.MarketData.Risk.RiskDetail.Books?"books":"holdings",
            Stress=prepared.Request.Stress};
        var payload=JsonSerializer.SerializeToNode(request,Json)!.AsObject();
        payload["engineVersion"]=EngineVersion;
        var supplemental=new JsonObject();
        var supplementalInputs=prepared.SupplementalMarkets.Concat(prepared.Economic?.CashAccumulationInputs??[])
            .Where(m=>m.Data.DefinitionRevision.RevisionId!=data.DefinitionRevision.RevisionId)
            .GroupBy(m=>m.Data.DefinitionRevision.RevisionId).Select(group=>
            {
                var first=group.First();var source=first.Data.Snapshot(first.Frame).WithKnowledge(contextId,SchedulePreview.ParseAt(prepared.Portfolio.Context.KnownAt));
                if(group.Any(m=>m.Data.ReferenceRevision!=first.Data.ReferenceRevision||
                    !m.Data.Snapshot(m.Frame).WithKnowledge(contextId,source.Knowledge!.KnownAt).HasSameInputs(source)))
                    throw new MarketDataException("risk_job_context","One retained native definition requires one exact complete source input selection.");
                return first;
            }).ToImmutableArray();
        foreach(var market in supplementalInputs.OrderBy(m=>m.Data.DefinitionRevision.RevisionId))
            supplemental.Add(market.Data.DefinitionRevision.RevisionId.ToString(),RetainedFrames.Record(market.Frame with {ContextId=contextId,SwapMarketSelections=null}));
        var retainedRoot=prepared.Economic?.Request.Implementation==PortfolioEconomicProjectionRequest.Version2?
            frame with{Source=frame.Source??CatalogueSource.From(data)}:frame;
        var pinnedFrame=RetainedFrames.Record(retainedRoot with {ContextId=contextId,SwapMarketSelections=supplementalInputs
            .ToImmutableDictionary(m=>m.Data.DefinitionRevision.RevisionId,m=>m.Frame.ObservationIds)});
        pinnedFrame["supplementalMarkets"]=supplemental;
        pinnedFrame["connectedMarkets"]=JsonSerializer.SerializeToNode(prepared.Portfolio.ConnectedMarkets,Json);
        pinnedFrame["scenarioAxes"]=JsonSerializer.SerializeToNode(CurveRiskAxes.Retained(prepared),Json);
        if(prepared.History is {} history)pinnedFrame["factorHistory"]=JsonSerializer.SerializeToNode(
            RetainedFactorHistory.Capture(history,await calculator.CaptureHistoryClock(connection,prepared.Portfolio.Context,history,ct)),Json);
        // The worker leaves out exactly the positions this submission left out (D220).
        pinnedFrame["excludedPositions"]=JsonSerializer.SerializeToNode(prepared.Portfolio.Excluded,Json);
        // Option calibrations are recomputed from the pinned inputs on replay, which must reproduce these receipts exactly.
        pinnedFrame["optionCalibrations"]=JsonSerializer.SerializeToNode(prepared.Portfolio.OptionCalibrations,Json);
        if(prepared.Portfolio.Policy.FuturesOptions?.ScenarioPolicy==OpenEtrm.MarketData.Trading.FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            pinnedFrame["volSurfaceBindings"]=JsonSerializer.SerializeToNode(prepared.Portfolio.VolSurfaceBindings,Json);
        if(prepared.Economic is {} economic)
            pinnedFrame["economicLifecycle"]=EconomicFrame(economic);
        var ppaSources=prepared.Portfolio.Ppas.SelectMany(p=>p.ReadContexts).Distinct().Order().ToImmutableArray();
        pinnedFrame["ppaReadContexts"]=JsonSerializer.SerializeToNode(ppaSources,Json);
        // The books and portfolios the run was asked for, as chosen: its results are shown only against a read of the same (D222).
        pinnedFrame["scope"]=ScopeFrame(body.Request.BookIds,body.Request.PortfolioIds,body.Request.TradeIds);
        if(run is not null)pinnedFrame["run"]=run;
        await using var command=ScheduleStore.Command(connection,
            "SELECT risk.submit_portfolio($1,$2,$3,$4,$5,$6::jsonb,$7::jsonb,$8::jsonb)::text",manifest.CatalogId,body.RequestId,contextId,
            data.DefinitionRevision.RevisionId,frame.At,payload.ToJsonString(Json),pinnedFrame.ToJsonString(Json),JsonSerializer.Serialize(body,Json));
        var submitted=JsonNode.Parse((string)(await command.ExecuteScalarAsync(ct))!)!.AsObject();
        return await Read(connection,manifest.CatalogId,(submitted["id"]??submitted["jobId"])!.GetValue<Guid>(),ct);
    }

    internal static async Task<object?> Replay(NpgsqlConnection connection,Guid catalog,SubmitPortfolioRiskJob body,CancellationToken ct)
    {
        await using var command=ScheduleStore.Command(connection,"SELECT risk.replay_submission($1,$2,$3::jsonb)",catalog,body.RequestId,JsonSerializer.Serialize(body,Json));
        var existing=await command.ExecuteScalarAsync(ct);
        return existing is Guid id?await Read(connection,catalog,id,ct):null;
    }

    internal static JsonObject EconomicFrame(PreparedLifecyclePortfolio prepared)
    {
        var proof=JsonSerializer.SerializeToNode(new{horizon=prepared.HorizonEvidence,products=prepared.ProductEvidence,
            optionCalibrations=prepared.CalibrationReceipts,inputFinals=prepared.FinalEvidence},Json)!.AsObject();
        if(prepared.Request.Implementation==PortfolioEconomicProjectionRequest.Version2)
            proof["cashAccumulation"]=JsonSerializer.SerializeToNode(prepared.CashAccumulationEvidence??
                throw new MarketDataException("risk_economic_evidence","Retain the explicit portfolio accumulation source proof."),Json);
        else if(prepared.CashAccumulationEvidence is not null||!prepared.CashAccumulationInputs.IsEmpty)
            throw new MarketDataException("risk_economic_evidence","Legacy economic profiles cannot carry explicit accumulation selections.");
        return proof;
    }

    // A retained job recomputes each option series' calibration from its pinned inputs. Its receipts, the numerical
    // policy of each series' model among them, must be the ones the job retained.
    internal static void RequireOptionCalibrations(JsonNode? retained,ImmutableArray<OpenEtrm.MarketData.Trading.FuturesOptionCalibrationReceipt> replayed)
    {
        if(retained is not JsonArray||!JsonNode.DeepEquals(retained,JsonSerializer.SerializeToNode(replayed,Json)))
            throw new MarketDataException("risk_option_calibration","The replayed option calibrations differ from the receipts the job retained.");
    }

    // A vol_surface_bound_v1 retained job must replay exactly the pinned binding and stored surface revisions it admitted.
    internal static void RequireVolSurfaceBindings(bool surfaceBound,JsonNode? retained,ImmutableArray<RetainedVolSurfaceBinding> replayed)
    {
        if(!surfaceBound)
        {
            if(retained is not null||!replayed.IsEmpty)
                throw new MarketDataException("risk_job_input","Only a vol_surface_bound_v1 risk job may retain volatility surface pins.");
            return;
        }
        if(retained is not JsonArray||!JsonNode.DeepEquals(retained,JsonSerializer.SerializeToNode(replayed,Json)))
            throw new MarketDataException("risk_job_input","The replayed volatility surface pins differ from the revisions the job retained.");
    }

    internal static void RequireEconomicFrame(JsonNode? retained,PreparedLifecyclePortfolio? prepared)
    {
        if(prepared is null?retained is not null:retained is not JsonObject||!JsonNode.DeepEquals(retained,EconomicFrame(prepared)))
            throw new MarketDataException("risk_economic_evidence","Economic replay must reproduce the complete retained horizon, product sources and exact-instant option calibration receipts.");
    }

    /// <summary>A part's run as its retained frame states it, once its identity, part and part count are the run's own.</summary>
    internal static JsonObject RunFrame(RiskJobRun run)
    {
        if(run.Id==Guid.Empty||run.Parts is < 1 or > RiskJobRun.MaxParts||run.Part<1||run.Part>run.Parts)
            throw new MarketDataException("risk_job_run",$"State the run's identity, its part count of at most {RiskJobRun.MaxParts} and the number of this part within it.");
        return JsonSerializer.SerializeToNode(run,Json)!.AsObject();
    }

    /// <summary>The books and portfolios a run was asked for, in the order they were chosen, as its retained frame keeps them.</summary>
    internal static JsonObject ScopeFrame(ImmutableArray<Guid> bookIds,ImmutableArray<Guid> portfolioIds)=>
        JsonSerializer.SerializeToNode(new{bookIds,portfolioIds},Json)!.AsObject();
    internal static JsonObject ScopeFrame(ImmutableArray<Guid> bookIds,ImmutableArray<Guid> portfolioIds,ImmutableArray<Guid>? tradeIds)=>
        tradeIds is null?ScopeFrame(bookIds,portfolioIds):JsonSerializer.SerializeToNode(new{bookIds,portfolioIds,tradeIds},Json)!.AsObject();
    internal static void RequireTradeScope(ImmutableArray<Guid>? requested,JsonNode? scope)
    {
        var stated=scope?["tradeIds"]?.Deserialize<ImmutableArray<Guid>>(Json);
        if(!Equals(requested is {} a?string.Join(',',a.Order()):null,stated is {} b?string.Join(',',b.Order()):null))
            throw new MarketDataException("risk_trade_scope","The retained request and scope must identify the same selected trades.");
    }

    public static async Task<object> Read(NpgsqlConnection connection,Guid catalog,Guid id,CancellationToken ct,bool cancel=false,string? expectedConvention=null,bool expose=true)
    {
        async Task<JsonObject> ReadValue()
        {
            await using var command=ScheduleStore.Command(connection,"SELECT risk.read($1)::text",id);
            var value=JsonNode.Parse((string)(await command.ExecuteScalarAsync(ct))!)!.AsObject();
            if(expectedConvention is not null&&value["convention"]?.GetValue<string>()!=expectedConvention)
                throw new MarketDataException("risk_job_convention","This job belongs to a different retained risk operation.");
            return value;
        }
        var value=await ReadValue();
        if(cancel)
        {
            await using var cancellation=ScheduleStore.Command(connection,"SELECT risk.cancel($1)",id);
            await cancellation.ExecuteScalarAsync(ct);
            value=await ReadValue();
        }
        var receipt=await Receipt(connection,catalog,value,ct,expose);
        if(receipt["result"] is JsonObject result)
        {
            var summary=result["reportStorage"] is null?result:result["summary"]!;
            receipt["underStatedPricingPolicy"]=PortfolioRiskPreview.UnderStatedPricingPolicy(summary);
            receipt["statedPricingPolicyId"]=RiskPricingPolicies.StatedId(summary);
            if(result["reportStorage"] is {} artifact)
            {
                receipt["resultArtifact"]=artifact.DeepClone();receipt["result"]=null;
            }
        }
        await RequireCurrentAccess(connection,catalog,ct);
        return receipt;
    }

    internal static async Task<object> ReadChunk(NpgsqlConnection connection,Guid catalog,AsyncReadReportChunk request,CancellationToken ct)
    {
        await Read(connection,catalog,request.Id,ct,expectedConvention:PortfolioRiskPreview.Convention);
        await using var command=ScheduleStore.Command(connection,"SELECT risk.read_report_chunk($1,$2,$3)::text",request.Id,request.Digest,request.Index);
        var value=JsonNode.Parse((string)(await command.ExecuteScalarAsync(ct))!)!.AsObject();
        await Read(connection,catalog,request.Id,ct,expectedConvention:PortfolioRiskPreview.Convention);
        return value;
    }

    public static async Task<object> List(NpgsqlConnection connection,Guid catalog,string convention,CancellationToken ct)
    {
        await using var command=ScheduleStore.Command(connection,"SELECT risk.list($1,$2)::text",catalog,convention);
        var values=JsonNode.Parse((string)(await command.ExecuteScalarAsync(ct))!)!.AsArray();
        foreach(var value in values)await Receipt(connection,catalog,value!.AsObject(),ct);
        await RequireCurrentAccess(connection,catalog,ct);
        return values;
    }

    public static async Task<object> StatisticalArchive(NpgsqlConnection connection,Guid catalog,int limit,DateTimeOffset? before,Guid? id,string method,CancellationToken ct)
    {
        var sql=method switch{
            "parametric"=>"SELECT risk.archive_parametric($1,$2,$3::timestamptz,$4::uuid)::text",
            "monte_carlo"=>"SELECT risk.archive_monte_carlo($1,$2,$3::timestamptz,$4::uuid)::text",
            "historical"=>"SELECT risk.archive_historical($1,$2,$3::timestamptz,$4::uuid)::text",
            "statistical"=>"SELECT risk.archive_statistical($1,$2,$3::timestamptz,$4::uuid)::text",
            _=>throw new MarketDataException("risk_archive_input","Choose a supported statistical report method.")};
        await using var command=ScheduleStore.Command(connection,sql,catalog,limit,
            before is {} at?at:DBNull.Value,id is {} key?key:DBNull.Value);
        var value=JsonNode.Parse((string)(await command.ExecuteScalarAsync(ct))!)!.AsObject();
        foreach(var item in value["items"]!.AsArray())await Receipt(connection,catalog,item!.AsObject(),ct);
        await RequireCurrentAccess(connection,catalog,ct);return value;
    }

    private static async Task RequireCurrentAccess(NpgsqlConnection connection,Guid catalog,CancellationToken ct)
    {
        await using var check=ScheduleStore.Command(connection,
            "SELECT security.trading_access($1,'ReadTrades') AND security.market_access($1,'ReadMarketData') AND security.has_permission('RunScenario')",catalog);
        if(!Equals(await check.ExecuteScalarAsync(ct),true))throw new PreviewDeniedException();
    }

    private static async Task<JsonObject> Receipt(NpgsqlConnection connection,Guid catalog,JsonObject value,CancellationToken ct,bool expose=false)
    {
        if(value["id"] is null)value["id"]=value["jobId"]?.DeepClone();
        var contextId=value["contextId"]!.GetValue<Guid>();
        var inputs=value["sourceInputs"]?.Deserialize<ReadInputCoordinates>(Json)??throw new InvalidOperationException("Missing job input coordinates.");
        var source=await inputs.ResolveSnapshot(connection,catalog,ct);
        if(source.Context.ContextId!=contextId)throw new PreviewDeniedException();
        if(expose)ReadReferences.Expose(catalog,source);
        value["context"]=JsonSerializer.SerializeToNode(source.Context,Json);
        value["asOf"]=value["valuationAt"]?.DeepClone();
        var code=value["errorCode"]?.GetValue<string>();
        var message=code switch
        {
            "risk_result_limit"=>"The report exceeds the retained result limit. Select book totals or a smaller explicit scope for a new run.",
            "risk_input_timeout"=>"Loading the retained inputs exceeded the worker's authority window. Review worker and database capacity before retrying.",
            "risk_timeout"=>"The calculation exceeded the configured worker timeout. Review the workload and worker limits before submitting a new run.",
            "risk_engine_version"=>"This run requires the exact engine version captured at submission.",
            "risk_job_authority_changed"=>"Authority changed after submission. Review current access before submitting a new run.",
            "risk_pca_hybrid_qualification"=>"The hybrid model failed qualification and full-PV fallback was not selected. Review the model settings or explicitly allow full-PV fallback for a new run.",
            "price_domain"=>"A stressed or bumped quote is outside its permitted price range. Review the explicit shifts and bump sizes.",
            "scenario_volatility"=>"A stressed or bumped volatility is outside its permitted strictly positive range. Review the explicit volatility shifts and bump sizes.",
            "vol_surface_shock_default_stale"=>"The surface definition's active default volatility shock changed before the fit completed. Reload and submit a new fit.",
            "vol_surface_shock_default_mismatch"=>"The fit's volatility bump did not match the surface definition's active default shock.",
            "vol_surface_shock_default_context"=>"The surface definition or its default volatility shock was not known at the fit's knowledge cutoff.",
            "vol_surface_definition_source" or "vol_surface_definition_denied"=>"The selected volatility surface definition is unavailable at the fit's context.",
            string c when VolSurfaceBindingStore.RefusalCode(c)=>VolSurfaceBindingStore.Refusal(c),
            _=>"The risk job could not complete under its retained inputs and current authority."
        };
        value["error"]=code is null?null:JsonSerializer.SerializeToNode(new {code,message},Json);
        return value;
    }
}
