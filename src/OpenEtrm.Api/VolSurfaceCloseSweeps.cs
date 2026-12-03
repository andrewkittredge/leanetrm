using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.Automation;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

// Scheduled close-triggered volatility surface fitting sweeps (D512 Phase B / D519):
// explicit per-session enrollment watching one close session in a bounded business-day window and
// dispatching standard vol_surface_fit_v1 risk jobs for each enrolled published surface definition.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceSweepTarget([property: JsonRequired] Guid Id, [property: JsonRequired] int Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceSweepSensitivities([property: JsonRequired] string Policy, [property: JsonRequired] PnlBumpSelection Bump);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceSweepSource(
    string Session,
    string From,
    string To,
    ImmutableArray<VolSurfaceSweepTarget> Targets,
    VolSurfaceSweepSensitivities Sensitivities,
    string DiscoveryPolicy,
    string KnowledgePolicy,
    int PageLimit,
    int DispatchLimit)
{
    public const string Discovery = "vol_surface_close_sweep_v1";

    internal void Validate()
    {
        DateOnly from, to;
        try { from = DateWorkspace.Date(From); to = DateWorkspace.Date(To); }
        catch (MarketDataException) { throw VolSurfaceCloseSweepJobs.Invalid(); }
        if (string.IsNullOrWhiteSpace(Session) || from >= to || to.DayNumber - from.DayNumber > 366 ||
            Targets.IsDefaultOrEmpty || Targets.Length > 64 ||
            Targets.Any(t => t is null || t.Id == Guid.Empty || t.Version is < 1 or > VolSurfaceDefinitions.MaxVersion) ||
            Targets.Distinct().Count() != Targets.Length ||
            Sensitivities is null || Sensitivities.Policy != FuturesOptionSensitivities.Policy || Sensitivities.Bump is null ||
            DiscoveryPolicy != Discovery || KnowledgePolicy != LifecycleScheduleDefinition.CurrentKnowledge ||
            PageLimit is < 1 or > 8 || DispatchLimit < 1 || DispatchLimit > PageLimit)
            throw VolSurfaceCloseSweepJobs.Invalid();
        try { _ = TradingPnlReport.Select(Sensitivities.Bump); }
        catch (MarketDataException) { throw VolSurfaceCloseSweepJobs.Invalid(); }
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record VolSurfaceSweepEnrollmentRequest(
    JobCreate Schedule,
    Guid EnrollmentId,
    [property: JsonRequired] int ExpectedRevision,
    [property: JsonRequired] Guid? JobId,
    [property: JsonRequired] int? ExpectedJobVersion,
    VolSurfaceSweepSource Source);

public static class VolSurfaceCloseSweepJobs
{
    public const string Operation = "vol_surface_close_sweep_v1";

    public static Guid DeterministicRequestId(Guid profileId, Guid closeId, Guid definitionId, int definitionVersion, int priorFailedAttempts = 0)
    {
        if (profileId == Guid.Empty || closeId == Guid.Empty || definitionId == Guid.Empty ||
            definitionVersion is < 1 or > VolSurfaceDefinitions.MaxVersion || priorFailedAttempts < 0)
            throw Invalid();
        var key = priorFailedAttempts == 0
            ? $"{Operation}/{profileId:D}/{closeId:D}/{definitionId:D}/{definitionVersion}"
            : $"{Operation}/{profileId:D}/{closeId:D}/{definitionId:D}/{definitionVersion}/retry/{priorFailedAttempts}";
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    public static void ValidateEnrollment(VolSurfaceSweepEnrollmentRequest? request) => _ = CanonicalizeEnrollment(request);

    public static VolSurfaceSweepEnrollmentRequest CanonicalizeEnrollment(VolSurfaceSweepEnrollmentRequest? request)
    {
        if (request?.Schedule is null || request.Source is null || request.EnrollmentId == Guid.Empty || request.ExpectedRevision < 0 ||
            (request.ExpectedRevision == 0 ? request.JobId is not null || request.ExpectedJobVersion is not null
             : request.JobId is null || request.JobId == Guid.Empty || request.ExpectedJobVersion is null or < 1))
            throw Invalid();
        request.Source.Validate();
        request.Schedule.ValidateSchedule();
        if (request.Schedule.Operation != Operation || request.Schedule.TimeoutSeconds > RuntimeSet.MaxReadSeconds ||
            request.Schedule.IntervalSeconds is not (>= 60 and <= 3600) ||
            request.Schedule.ProfileId is not null || request.Schedule.ProfileVersion is not null ||
            !TradingInstant.IsSupported(request.Schedule.DueAt) || !TradingInstant.IsSupported(request.Schedule.ExpiresAt))
            throw Invalid();
        var canonicalTargets = request.Source.Targets
            .OrderBy(t => t.Id.ToString("D"), StringComparer.Ordinal)
            .ThenBy(t => t.Version)
            .ToImmutableArray();
        var bump = request.Source.Sensitivities.Bump;
        var canonicalBump = bump with
        {
            AbsoluteTolerance = ExactDecimal.Parse(bump.AbsoluteTolerance).ToString(),
            DeltaRelativeTolerance = ExactDecimal.Parse(bump.DeltaRelativeTolerance).ToString(),
            GammaRelativeTolerance = ExactDecimal.Parse(bump.GammaRelativeTolerance).ToString(),
        };
        return request with
        {
            Source = request.Source with
            {
                Targets = canonicalTargets,
                Sensitivities = request.Source.Sensitivities with { Bump = canonicalBump },
            },
        };
    }

    public static string? FailureCode(Exception failure)
    {
        if (failure is MarketDataException market) return market.Code;
        if (failure is OpenEtrm.Shared.Temporal.TemporalException temporal) return temporal.Code;
        if (failure is PreviewDeniedException) return "vol_surface_sweep_denied";
        if (failure is PostgresException native && native.SqlState is "P0001" or "42501")
        {
            var code = native.MessageText.Split(':', 2)[0];
            if (code.Length is > 0 and <= 64 && code.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_') &&
                new[] { "vol_surface_", "risk_job_", "option_", "close_", "knowledge_", "temporal_", "job_", "occurrence_" }.Any(code.StartsWith))
                return code;
        }
        return null;
    }

    internal static async Task<object> Choices(NpgsqlConnection c, PreviewDatabase database, CancellationToken ct)
    {
        var value = await LifecycleNative.Read(c, "SELECT automation.vol_surface_sweep_choices($1)::text", ct, database.Manifest.CatalogId);
        return new
        {
            sessions = value.GetProperty("sessions"),
            definitions = value.GetProperty("definitions"),
            canEnroll = value.GetProperty("canEnroll").GetBoolean(),
            operation = Operation,
            discoveryPolicy = VolSurfaceSweepSource.Discovery,
            knowledgePolicy = LifecycleScheduleDefinition.CurrentKnowledge,
            sensitivityPolicy = FuturesOptionSensitivities.Policy,
            offeredBump = TradingPnlReport.Offered,
            ticks = new { min = 1, max = PnlFactorBump.MaximumTicks },
            priceSteps = PnlFactorBump.SelectablePriceSteps,
            maximumTargets = 64,
            maximumPage = 8,
            maximumTimeoutSeconds = RuntimeSet.MaxReadSeconds,
            maximumAttempts = 3,
            minimumIntervalSeconds = 60,
            maximumIntervalSeconds = 3600,
            maximumWindowDays = 366,
        };
    }

    internal static async Task<VolSurfaceSweepWrite> Save(NpgsqlConnection c, PreviewDatabase database, VolSurfaceSweepEnrollmentRequest request, CancellationToken ct)
    {
        var canonical = CanonicalizeEnrollment(request);
        var body = JsonSerializer.SerializeToElement(canonical, LifecycleNative.Json);
        var value = await LifecycleNative.Read(c, "SELECT automation.save_vol_surface_sweep_enrollment($1,$2::jsonb)::text", ct,
            database.Manifest.CatalogId, body.GetRawText());
        var receipt = new VolSurfaceSweepWrite(database.Manifest.CatalogId, body, value.Instant("authorityUntil"),
            JsonSerializer.SerializeToElement(new { operationId = canonical.Schedule.RequestId, job = value.GetProperty("outcome") }, LifecycleNative.Json));
        database.RegisterCommitAdmission(c, receipt);
        return receipt;
    }

    internal static async Task<VolSurfaceSweepResult> Read(NpgsqlConnection c, PreviewDatabase database, Guid job, CancellationToken ct)
    {
        var value = await LifecycleNative.Read(c, "SELECT automation.vol_surface_sweep_job_result($1)::text", ct, job);
        var result = new VolSurfaceSweepResult(job, value.Instant("authorityUntil"), value.GetProperty("outcome"));
        database.RegisterCommitAdmission(c, result);
        return result;
    }

    internal static MarketDataException Invalid() => new("vol_surface_sweep_enrollment",
        "Choose one close session, a bounded business-day window, explicit published surface definitions, option sensitivity bump settings, and polling limits.");
}

internal sealed record VolSurfaceSweepWrite(Guid Catalog, JsonElement Request, DateTimeOffset AuthorityUntil, JsonElement Outcome) : ICommitAdmission
{
    public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT automation.require_vol_surface_sweep_command($1,$2::jsonb,$3)",
            Catalog, Request.GetRawText(), AuthorityUntil);
        await command.ExecuteNonQueryAsync(ct);
    }
}

internal sealed record VolSurfaceSweepResult(Guid Job, DateTimeOffset AuthorityUntil, JsonElement Outcome) : ICommitAdmission
{
    public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT automation.require_vol_surface_sweep_result($1,$2)",
            Job, AuthorityUntil);
        await command.ExecuteNonQueryAsync(ct);
    }
}
