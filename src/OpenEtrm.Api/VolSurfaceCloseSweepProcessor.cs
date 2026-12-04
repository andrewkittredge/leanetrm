using System.Data;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using OpenEtrm.Automation;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;

namespace OpenEtrm.Api;

// Executes a claimed vol_surface_close_sweep_v1 page: captures the waiting close in force and
// target page, dispatches standard vol_surface_fit_v1 jobs into risk.jobs under the run's
// scoped service context (no AmendTrade/BookTrade), and seals the scan receipt atomically.
public sealed class VolSurfaceCloseSweepProcessor(NpgsqlDataSource scheduler, NpgsqlDataSource runtime, PreviewManifest manifest)
{
    private static readonly HashSet<string> TargetRefusalCodes = new(StringComparer.Ordinal)
    {
        "vol_surface_shock_default_required",
        "vol_surface_shock_default_stale",
        "vol_surface_shock_default_mismatch",
        "vol_surface_shock_default_source",
        "vol_surface_definition_required",
        "vol_surface_definition_source",
        "vol_surface_definition_mismatch",
        "vol_surface_product",
        "vol_surface_context",
        "vol_surface_input",
        "option_sensitivity_policy",
        "option_terms",
        "market_inputs_missing",
        "pnl_factor_bump",
    };

    private sealed record DispatchReceipt(Guid DefinitionId, int DefinitionVersion, string State, string? Reason, Guid? RiskJobId);

    public async Task Process(JobClaim claim, CancellationToken ct)
    {
        if (claim.Operation != VolSurfaceCloseSweepJobs.Operation)
            throw new AutomationException("job_operation", "Select an owned volatility surface close sweep occurrence.");
        await OccurrenceReadAdmission.Admit(scheduler, runtime, manifest, claim, ct);
        await using var issue = scheduler.CreateCommand("SELECT automation.issue_vol_surface_sweep_context($1,$2,$3)");
        issue.Parameters.AddWithValue(claim.Id);
        issue.Parameters.AddWithValue(claim.Fence);
        issue.Parameters.AddWithValue(claim.WorkerId);
        var token = (Guid)(await issue.ExecuteScalarAsync(ct) ?? throw Invalid());

        await using var connection = await runtime.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        await using (var bind = ScheduleStore.Command(connection, "SELECT security.use_context($1)", token))
            await bind.ExecuteNonQueryAsync(ct);
        await using (var limits = ScheduleStore.Command(connection, "SET LOCAL statement_timeout='30s';SET LOCAL lock_timeout='5s'"))
            await limits.ExecuteNonQueryAsync(ct);

        await using var sweepDatabase = new PreviewDatabase(manifest, runtime);
        using var admitted = sweepDatabase.OwnReadTransaction(connection, transaction);

        var captured = await LifecycleNative.Read(connection, "SELECT automation.capture_vol_surface_sweep_source()::text", ct);
        var closeElement = captured.GetProperty("close");
        var changedAnchor = captured.GetProperty("changedAnchor").GetBoolean();
        if (closeElement.ValueKind == JsonValueKind.Null)
        {
            await Publish(connection, null, [], false, changedAnchor, ct);
            await admitted.Commit(ct);
            return;
        }

        var profileId = captured.Id("profileId");
        var source = captured.GetProperty("source").Deserialize<VolSurfaceSweepSource>(LifecycleNative.Json) ?? throw Invalid();
        source.Validate();
        var closeId = closeElement.Id("id");
        var hasMoreTargets = captured.GetProperty("hasMoreTargets").GetBoolean();
        var targets = captured.GetProperty("targets").EnumerateArray().ToArray();

        // Savepoint before binding market context or submitting any risk.jobs row: if the close is replaced
        // or the knowledge clock advances concurrently before admission completes, roll back the entire page
        // cleanly and record a 1-second retry scan instead of blocking the recurring sweep job.
        await using (var batchSave = ScheduleStore.Command(connection, "SAVEPOINT vol_surface_sweep_batch"))
            await batchSave.ExecuteNonQueryAsync(ct);

        var dispatches = new List<DispatchReceipt>(targets.Length);
        var dispatched = 0;
        var backpressure = false;
        try
        {
            var closeHeader = await MarketCloses.Read(connection, manifest.CatalogId, closeId, ct);
            if (closeHeader.Definition.CatalogId != manifest.CatalogId) throw Invalid();

            var businessDate = closeHeader.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var context = (await new KnowledgeResolver(manifest.CatalogId).Source(connection, new(businessDate, null, "current"), ct)).Context;
            await PinnedContext.BindExact(connection, manifest.CatalogId, context, ct);
            await TradingContext.Bind(connection, manifest.CatalogId, context, closeHeader.At, ct);
            var frame = await MarketCloses.Frame(connection, manifest.CatalogId, closeHeader.Id, context.ContextId, ct);
            var view = TradingView.Retained(frame, context);

            foreach (var target in targets)
            {
                var defId = target.Id("definitionId");
                var defVersion = target.GetProperty("version").GetInt32();
                var productCode = target.GetProperty("product").Text("code");
                var model = target.Text("model");
                var priorFailedAttempts = target.TryGetProperty("priorFailedAttempts", out var attemptsEl) && attemptsEl.ValueKind == JsonValueKind.Number
                    ? attemptsEl.GetInt32() : 0;

                if (target.TryGetProperty("existingJobId", out var existingEl) && existingEl.ValueKind == JsonValueKind.String)
                {
                    dispatches.Add(new(defId, defVersion, "existing_job", null, existingEl.GetGuid()));
                    continue;
                }
                if (dispatched >= source.DispatchLimit)
                {
                    backpressure = true;
                    dispatches.Add(new(defId, defVersion, "deferred", "dispatch_limit", null));
                    continue;
                }

                await using (var targetSave = ScheduleStore.Command(connection, "SAVEPOINT vol_surface_sweep_target"))
                    await targetSave.ExecuteNonQueryAsync(ct);
                try
                {
                    var shockStates = await VolSurfaceShockDefaultStore.ReadActive(
                        connection, manifest.CatalogId, context.ContextId!.Value, closeHeader.At,
                        [new VolSurfaceShockOwner(manifest.CatalogId, defId, defVersion)], ct);
                    var activeShock = shockStates.SingleOrDefault()?.Selected
                        ?? throw new MarketDataException("vol_surface_shock_default_required", VolSurfaceShockDefaultStore.Refusal("vol_surface_shock_default_required"));
                    var sensitivities = new OptionSensitivityRequest(
                        source.Sensitivities.Policy,
                        source.Sensitivities.Bump,
                        activeShock.Default.Amount!,
                        null,
                        activeShock.Default.Basis!);
                    var requestId = VolSurfaceCloseSweepJobs.DeterministicRequestId(profileId, closeHeader.Id, defId, defVersion, priorFailedAttempts);
                    var fitRequest = new VolSurfaceFitRequest(
                        requestId, frame.Id, productCode, model, sensitivities,
                        closeHeader.Definition.RevisionId, new(defId, defVersion));
                    var (jobId, jobState) = await VolSurfaceStore.SubmitFit(connection, sweepDatabase, view, fitRequest, ct);
                    if (jobState is not ("queued" or "running" or "completed"))
                        throw new MarketDataException("vol_surface_sweep_result", "The dispatched volatility surface fit job is not active.");

                    await using (var releaseTarget = ScheduleStore.Command(connection, "RELEASE SAVEPOINT vol_surface_sweep_target"))
                        await releaseTarget.ExecuteNonQueryAsync(ct);
                    dispatched++;
                    dispatches.Add(new(defId, defVersion, "queued", null, jobId));
                }
                catch (Exception ex) when (TryTargetRefusalCode(ex, out var reason))
                {
                    await using var rollbackTarget = ScheduleStore.Command(connection,
                        "ROLLBACK TO SAVEPOINT vol_surface_sweep_target;RELEASE SAVEPOINT vol_surface_sweep_target");
                    await rollbackTarget.ExecuteNonQueryAsync(CancellationToken.None);
                    dispatches.Add(new(defId, defVersion, "refused", reason, null));
                }
            }

            await using (var releaseBatch = ScheduleStore.Command(connection, "RELEASE SAVEPOINT vol_surface_sweep_batch"))
                await releaseBatch.ExecuteNonQueryAsync(ct);
            await Publish(connection, closeHeader.Id, dispatches, backpressure, hasMoreTargets, ct);
            await admitted.Commit(ct);
        }
        catch (Exception ex) when (IsTransientBatchRace(ex))
        {
            await using var rollbackBatch = ScheduleStore.Command(connection,
                "ROLLBACK TO SAVEPOINT vol_surface_sweep_batch;RELEASE SAVEPOINT vol_surface_sweep_batch");
            await rollbackBatch.ExecuteNonQueryAsync(CancellationToken.None);
            await Publish(connection, null, [], false, true, ct);
            await admitted.Commit(ct);
        }
    }

    private static async Task Publish(NpgsqlConnection connection, Guid? closeId, List<DispatchReceipt> dispatches,
        bool backpressure, bool more, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(dispatches, LifecycleNative.Json);
        await using var cmd = ScheduleStore.Command(connection,
            "SELECT automation.publish_vol_surface_sweep_result($1::uuid,$2::jsonb,$3,$4)::text",
            (object?)closeId ?? DBNull.Value, payload, backpressure, more);
        _ = await cmd.ExecuteScalarAsync(ct);
    }

    internal static bool TryTargetRefusalCode(Exception ex, out string code)
    {
        if (ex is MarketDataException m && TargetRefusalCodes.Contains(m.Code))
        {
            code = m.Code;
            return true;
        }
        if (ex is PostgresException pg)
        {
            var token = pg.MessageText.Split(':', 2)[0];
            if (pg.SqlState == "P0001" && TargetRefusalCodes.Contains(token))
            {
                code = token;
                return true;
            }
            if (pg.SqlState == "42501" && token == "vol_surface_shock_default_source")
            {
                code = token;
                return true;
            }
        }
        code = string.Empty;
        return false;
    }

    internal static bool IsTransientBatchRace(Exception ex)
    {
        if (ex is MarketDataException m && m.Code is "close_replaced" or "historical_read_only")
            return true;
        if (ex is PostgresException pg && pg.SqlState == "P0001" &&
            pg.MessageText.Split(':', 2)[0] is "close_replaced" or "historical_read_only")
            return true;
        return false;
    }

    private static MarketDataException Invalid() => new("vol_surface_sweep_scope",
        "The volatility surface close sweep occurrence requires a valid enrolled close session, published targets and execution context.");
}
