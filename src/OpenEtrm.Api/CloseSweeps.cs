using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.Automation;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

// A close-triggered lifecycle sweep (D493): one close session, explicit books and actions. SQL computes and
// dispatches each page; this layer validates the request shape and routes a claimed scan to that operation.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CloseSweepSource(string Session, string From, string To, ImmutableArray<Guid> BookIds, ImmutableArray<string> Actions,
    [property: JsonRequired] Guid? FuturesPolicyId, [property: JsonRequired] int? FuturesPolicyRevision,
    [property: JsonRequired] string? SwapDuePolicy, [property: JsonRequired] bool PhysicalDelivery,
    string DiscoveryPolicy, string KnowledgePolicy, int PageLimit, int DispatchLimit, int ChildTimeoutSeconds, int ChildMaximumAttempts)
{
    public const string Discovery = "lifecycle_close_sweep_v1";
    public const string SwapDue = "swap_period_ended_by_close_business_day_v1";
    public static readonly ImmutableArray<string> Supported = ["futures.margin", "option.expiry", "swap.determine"];

    internal void Validate()
    {
        var from = DateWorkspace.Date(From); var to = DateWorkspace.Date(To);
        var futures = !Actions.IsDefault && Actions.Contains("futures.margin");
        var swaps = !Actions.IsDefault && Actions.Contains("swap.determine");
        if (string.IsNullOrWhiteSpace(Session) || from >= to || to.DayNumber - from.DayNumber > 366 ||
            BookIds.IsDefaultOrEmpty || BookIds.Length > 64 || BookIds.Any(id => id == Guid.Empty) || BookIds.Distinct().Count() != BookIds.Length ||
            Actions.IsDefaultOrEmpty || Actions.Distinct().Count() != Actions.Length || Actions.Any(a => !Supported.Contains(a)) ||
            futures != (FuturesPolicyId is { } policy && policy != Guid.Empty && FuturesPolicyRevision is >= 1) ||
            !futures && (FuturesPolicyId is not null || FuturesPolicyRevision is not null) ||
            swaps != (SwapDuePolicy == SwapDue) || !swaps && SwapDuePolicy is not null ||
            PhysicalDelivery && !futures && !Actions.Contains("option.expiry") ||
            DiscoveryPolicy != Discovery || KnowledgePolicy != LifecycleScheduleDefinition.CurrentKnowledge ||
            PageLimit is < 1 or > 8 || DispatchLimit < 1 || DispatchLimit > PageLimit || ChildTimeoutSeconds is < 1 or > 30 || ChildMaximumAttempts is < 1 or > 3)
            throw CloseSweepJobs.Invalid();
    }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CloseSweepEnrollmentRequest(JobCreate Schedule, Guid EnrollmentId, [property: JsonRequired] int ExpectedRevision,
    [property: JsonRequired] Guid? JobId, [property: JsonRequired] int? ExpectedJobVersion, CloseSweepSource Source);

internal static class CloseSweepJobs
{
    internal static async Task<object> Choices(NpgsqlConnection c, PreviewDatabase database, CancellationToken ct)
    {
        var value = await LifecycleNative.Read(c, "SELECT automation.close_sweep_choices($1)::text", ct, database.Manifest.CatalogId);
        return new
        {
            sessions = value.GetProperty("sessions"),
            books = value.GetProperty("books"),
            futuresPolicies = value.GetProperty("futuresPolicies"),
            canEnroll = value.GetProperty("canEnroll").GetBoolean(),
            canSweepOptions = value.GetProperty("canSweepOptions").GetBoolean(),
            canDeliverPhysically = value.GetProperty("canDeliverPhysically").GetBoolean(),
            actions = CloseSweepSource.Supported,
            discoveryPolicy = CloseSweepSource.Discovery,
            swapDuePolicy = CloseSweepSource.SwapDue,
            knowledgePolicy = LifecycleScheduleDefinition.CurrentKnowledge,
            maximumPage = 8,
            maximumTimeoutSeconds = 30,
            maximumAttempts = 3,
            minimumIntervalSeconds = 60,
            maximumIntervalSeconds = 3600,
            maximumWindowDays = 366
        };
    }

    internal static async Task<LifecycleScheduleWrite> Save(NpgsqlConnection c, PreviewDatabase database, CloseSweepEnrollmentRequest request, CancellationToken ct)
    {
        if (request?.Schedule is null || request.Source is null || request.EnrollmentId == Guid.Empty || request.ExpectedRevision < 0 ||
            (request.ExpectedRevision == 0 ? request.JobId is not null || request.ExpectedJobVersion is not null
             : request.JobId is null || request.JobId == Guid.Empty || request.ExpectedJobVersion is null or < 1)) throw Invalid();
        request.Source.Validate(); request.Schedule.ValidateSchedule();
        if (request.Schedule.Operation != LifecycleScheduleJobs.Operation || request.Schedule.TimeoutSeconds > RuntimeSet.MaxReadSeconds ||
            request.Schedule.IntervalSeconds is not (>= 60 and <= 3600) || request.Schedule.ProfileId is not null || request.Schedule.ProfileVersion is not null)
            throw Invalid();
        var body = JsonSerializer.SerializeToElement(request, LifecycleNative.Json);
        var value = await LifecycleNative.Read(c, "SELECT automation.save_close_sweep_enrollment($1,$2::jsonb)::text", ct,
            database.Manifest.CatalogId, body.GetRawText());
        var receipt = new LifecycleScheduleWrite(database.Manifest.CatalogId, body, value.Instant("authorityUntil"),
            JsonSerializer.SerializeToElement(new { operationId = request.Schedule.RequestId, job = value.GetProperty("outcome") }, LifecycleNative.Json));
        database.RegisterCommitAdmission(c, receipt); return receipt;
    }

    // The page and its discovery result commit together; the owned read transaction finishes the run's read admission.
    internal static async Task Process(NpgsqlConnection c, CancellationToken ct) =>
        _ = await LifecycleNative.Read(c, "SELECT automation.publish_lifecycle_result('discovery',NULL,automation.run_close_sweep_page())::text", ct);

    internal static MarketDataException Invalid() => new("close_sweep_enrollment",
        "Choose one close session, a bounded business-day window, explicit books and actions, the futures policy when futures are swept, physical delivery and execution limits.");
}
