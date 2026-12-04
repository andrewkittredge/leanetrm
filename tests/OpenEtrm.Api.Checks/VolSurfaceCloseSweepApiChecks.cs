using System.Collections.Immutable;
using System.Text.Json;
using OpenEtrm.Api;
using OpenEtrm.Automation;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Trading;

internal static class VolSurfaceCloseSweepApiChecks
{
    internal static void Run()
    {
        var now = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        var targetA = new VolSurfaceSweepTarget(Guid.NewGuid(), 1);
        var targetB = new VolSurfaceSweepTarget(Guid.NewGuid(), 2);
        var validBump = new PnlBumpSelection(1, 2, "0.000001", "0.15", "0.1");
        var validSens = new VolSurfaceSweepSensitivities(FuturesOptionSensitivities.Policy, validBump);
        var validSource = new VolSurfaceSweepSource(
            "synthetic_session", "2026-12-01", "2026-12-10",
            [targetA, targetB], validSens,
            VolSurfaceSweepSource.Discovery, LifecycleScheduleDefinition.CurrentKnowledge, 8, 2);
        var validSchedule = new JobCreate(
            Guid.NewGuid(), "Synthetic Vol Surface Sweep", VolSurfaceCloseSweepJobs.Operation,
            now, now.AddHours(2), 60, "UTC", "run_once", "forbid", 30, 2, null, null);
        var validRequest = new VolSurfaceSweepEnrollmentRequest(validSchedule, Guid.NewGuid(), 0, null, null, validSource);

        // 1. Valid enrollment passes validation without mutating or defaulting any field.
        VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest);

        // 2. Valid revision update requires jobId + expectedJobVersion >= 1.
        VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { ExpectedRevision = 1, JobId = Guid.NewGuid(), ExpectedJobVersion = 1 });

        // 3. Reject missing/invalid session, date window, targets, sensitivity settings, limits, schedule operation & unmapped JSON.
        Refuses("null request", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(null));
        Refuses("blank session", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Session = "   " } }));
        Refuses("reversed window", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { From = "2026-12-10", To = "2026-12-10" } }));
        Refuses("overlong window (>366d)", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { From = "2026-01-01", To = "2027-01-03" } }));
        Refuses("empty targets", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Targets = [] } }));
        Refuses("duplicate targets", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Targets = [targetA, targetA] } }));
        Refuses("zero target id", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Targets = [new(Guid.Empty, 1)] } }));
        Refuses("target version > 64", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Targets = [new(Guid.NewGuid(), 65)] } }));
        Refuses("wrong sensitivity policy", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Sensitivities = validSens with { Policy = "other" } } }));
        Refuses("invalid priceSteps=3", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Sensitivities = validSens with { Bump = validBump with { PriceSteps = 3 } } } }));
        Refuses("zero ticks", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Sensitivities = validSens with { Bump = validBump with { Ticks = 0 } } } }));
        Refuses("negative tolerance", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { Sensitivities = validSens with { Bump = validBump with { AbsoluteTolerance = "-0.01" } } } }));
        Refuses("dispatchLimit > pageLimit", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { PageLimit = 2, DispatchLimit = 3 } }));
        Refuses("pageLimit > 8", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Source = validSource with { PageLimit = 9, DispatchLimit = 1 } }));
        Refuses("wrong operation", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Schedule = validSchedule with { Operation = "lifecycle_action_v1" } }));
        Refuses("intervalSeconds < 60", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Schedule = validSchedule with { IntervalSeconds = 30 } }));
        Refuses("intervalSeconds > 3600", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Schedule = validSchedule with { IntervalSeconds = 3601 } }));
        Refuses("timeoutSeconds > 30", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { Schedule = validSchedule with { TimeoutSeconds = 31 } }));
        Refuses("expectedRevision=0 with jobId", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { JobId = Guid.NewGuid(), ExpectedJobVersion = 1 }));
        Refuses("expectedRevision=1 without jobId", () => VolSurfaceCloseSweepJobs.ValidateEnrollment(validRequest with { ExpectedRevision = 1, JobId = null, ExpectedJobVersion = null }));

        // 4. Unmapped JSON members are strictly rejected (no silent ignoring).
        var json = JsonSerializer.Serialize(validRequest, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var extraJson = json.TrimEnd('}') + ",\"unexpected\":true}";
        try
        {
            _ = JsonSerializer.Deserialize<VolSurfaceSweepEnrollmentRequest>(extraJson, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            throw new InvalidOperationException("Unmapped JSON member should have been rejected.");
        }
        catch (JsonException) { }

        // 5. Deterministic D238 request IDs: stable for identical inputs, distinct across closes, profiles, definitions, versions, and failed-attempt retries.
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var c1 = Guid.NewGuid();
        var c2 = Guid.NewGuid();
        var d1 = Guid.NewGuid();
        var idA = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 1);
        var idB = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 1);
        var idRetry1 = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 1, 1);
        var idRetry1Again = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 1, 1);
        var idReplacementClose = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c2, d1, 1);
        var idNewProfile = VolSurfaceCloseSweepJobs.DeterministicRequestId(p2, c1, d1, 1);
        var idNewVersion = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 2);
        if (idA == Guid.Empty || idA != idB || idRetry1 != idRetry1Again || idA == idRetry1)
            throw new InvalidOperationException("DeterministicRequestId must be stable per attempt count and distinct across retries.");
        if (idA == idReplacementClose || idA == idNewProfile || idA == idNewVersion)
            throw new InvalidOperationException("DeterministicRequestId must distinguish replacement closes, profile revisions and definition versions.");
        Refuses("negative priorFailedAttempts", () => _ = VolSurfaceCloseSweepJobs.DeterministicRequestId(p1, c1, d1, 1, -1));

        // 5b. Canonicalization sorts targets by (id, version) and normalizes decimal tolerance text for D238 replay.
        var hi = new VolSurfaceSweepTarget(Guid.Parse("ffffffff-ffff-4fff-8fff-ffffffffffff"), 2);
        var lo = new VolSurfaceSweepTarget(Guid.Parse("00000001-0000-4000-8000-000000000001"), 1);
        var uncanonical = validRequest with
        {
            Source = validSource with
            {
                Targets = [hi, lo],
                Sensitivities = validSens with { Bump = validBump with { AbsoluteTolerance = "0.0000010", DeltaRelativeTolerance = "0.150", GammaRelativeTolerance = "0.100" } },
            },
        };
        var canonical = VolSurfaceCloseSweepJobs.CanonicalizeEnrollment(uncanonical);
        if (canonical.Source.Targets[0] != lo || canonical.Source.Targets[1] != hi ||
            canonical.Source.Sensitivities.Bump.AbsoluteTolerance != "0.000001" ||
            canonical.Source.Sensitivities.Bump.DeltaRelativeTolerance != "0.15" ||
            canonical.Source.Sensitivities.Bump.GammaRelativeTolerance != "0.1")
            throw new InvalidOperationException("CanonicalizeEnrollment must deterministically sort targets and normalize tolerances.");

        // 6. FailureCode and target-vs-batch exception classification.
        if (VolSurfaceCloseSweepJobs.FailureCode(new MarketDataException("vol_surface_sweep_scope", "msg")) != "vol_surface_sweep_scope")
            throw new InvalidOperationException("MarketDataException code should map directly.");
        if (VolSurfaceCloseSweepJobs.FailureCode(new PreviewDeniedException()) != "vol_surface_sweep_denied")
            throw new InvalidOperationException("PreviewDeniedException should map to vol_surface_sweep_denied.");
        if (VolSurfaceCloseSweepJobs.FailureCode(new Npgsql.PostgresException("occurrence_inputs_conflict", "ERROR", "ERROR", "P0001")) != "occurrence_inputs_conflict")
            throw new InvalidOperationException("occurrence_inputs_conflict must map as a structured failure code.");
        if (VolSurfaceCloseSweepJobs.FailureCode(new InvalidOperationException("internal")) is not null)
            throw new InvalidOperationException("Unexpected runtime exception must not become a business failure code.");

        if (!VolSurfaceCloseSweepProcessor.TryTargetRefusalCode(new MarketDataException("vol_surface_shock_default_required", "msg"), out var code) || code != "vol_surface_shock_default_required")
            throw new InvalidOperationException("Missing shock default should classify as per-target refusal.");
        if (!VolSurfaceCloseSweepProcessor.TryTargetRefusalCode(new Npgsql.PostgresException("vol_surface_shock_default_source", "ERROR", "ERROR", "42501"), out var srcCode) || srcCode != "vol_surface_shock_default_source")
            throw new InvalidOperationException("42501 vol_surface_shock_default_source must classify as per-target refusal.");
        if (VolSurfaceCloseSweepProcessor.TryTargetRefusalCode(new Npgsql.PostgresException("job_fence", "ERROR", "ERROR", "42501"), out _))
            throw new InvalidOperationException("42501 job_fence must NOT classify as a per-target refusal.");
        if (VolSurfaceCloseSweepProcessor.TryTargetRefusalCode(new MarketDataException("close_replaced", "msg"), out _))
            throw new InvalidOperationException("close_replaced must NOT be classified as a per-target refusal.");
        if (!VolSurfaceCloseSweepProcessor.IsTransientBatchRace(new MarketDataException("close_replaced", "msg")) ||
            !VolSurfaceCloseSweepProcessor.IsTransientBatchRace(new MarketDataException("historical_read_only", "msg")))
            throw new InvalidOperationException("close_replaced and historical_read_only must classify as transient batch races.");
        if (VolSurfaceCloseSweepProcessor.IsTransientBatchRace(new MarketDataException("risk_job_denied", "msg")))
            throw new InvalidOperationException("Authorization denial must NOT classify as transient batch race.");

        Console.WriteLine("PASS VolSurfaceCloseSweepApiChecks");

        static void Refuses(string label, Action action)
        {
            try
            {
                action();
                throw new InvalidOperationException($"Expected refusal for: {label}");
            }
            catch (MarketDataException) { }
            catch (AutomationException) { }
        }
    }
}
