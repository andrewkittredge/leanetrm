using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json.Serialization;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.Shared.Temporal;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarketDatesRequest([property: JsonRequired] string? Curve, [property: JsonRequired] string TimeZone, [property: JsonRequired] string Session,
    RecipeDefinition? Definition = null, int? MaximumDates = null);
public sealed record MarketDateFrame(Guid Id, DateTimeOffset At, string Name, string BusinessDate);
// A session business day: its one close in force, and how many recorded closes it replaced (D334).
public sealed record MarketDateChoice(string Date, ImmutableArray<MarketDateFrame> Frames, int Replaced);
public sealed record UnavailableMarketDate(string Date, string Reason);
public sealed record MarketDatesResponse(ScheduleContext? Context, string? Curve, string TimeZone, string SelectionPolicy,
    ImmutableArray<MarketDateChoice> Dates, ImmutableArray<UnavailableMarketDate> Unavailable, string? MinDate, string? MaxDate)
{
    public FrameCatalogInfo? FrameCatalog { get; init; }
    public bool HasMoreCandidates { get; init; }
    [JsonIgnore] internal ImmutableArray<string> HiddenDays { get; init; } = [];
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record LastClosesRequest([property: JsonRequired] string Session);
// The newest close in force of the session that can price a listed curve. A curve with none is left out.
public sealed record CurveLastClose(string Curve, Guid Id, string BusinessDate, DateTimeOffset At);
public sealed record LastClosesResponse(ScheduleContext? Context, string Session, ImmutableArray<CurveLastClose> Curves);
internal delegate Task<IResult> MarketDatesOperation(HttpContext context, string session, MarketDatesRequest? customCalendar,
    Func<NpgsqlConnection, PinnedContext, ImmutableArray<InputFrame>, FrameCatalogInfo, CalendarReadCut?, CancellationToken, Task<object>> work);

// Calendar availability is a business read. It qualifies exact retained snapshot
// choices without filling prices, selecting a close, or widening knowledge.
public static class MarketDates
{
    public const string SelectionPolicy = "exact_snapshot_no_close_substitution_v1";
    internal static void MapMarketDates(this RouteGroupBuilder api, PreviewDatabase database, MarketDatesOperation operation)
    {
        api.MapPost("/market/dates", (HttpContext context, MarketDatesRequest body) => operation(context, body.Session, body.Definition is not null ? body : null, async (connection, pin, frames, catalog, cut, ct) =>
            (await Read(database, connection, pin, frames, body, cut, ct)) with { FrameCatalog = catalog }));
        api.MapPost("/market/last-closes", (HttpContext context, LastClosesRequest body) => operation(context, body.Session, null, async (connection, pin, frames, _, cut, ct) =>
            await LastCloses(database, connection, pin, frames, body, ct)));
    }
    public static async Task<MarketDatesResponse> Read(PreviewDatabase database, NpgsqlConnection connection, PinnedContext pin,
        ImmutableArray<InputFrame> frames, MarketDatesRequest request, CancellationToken ct)
    {
        var cut = await PrepareCut(database, connection, pin, frames, request, ct);
        return await Read(database, connection, pin, frames, request, cut, ct);
    }

    internal static async Task<CalendarReadCut?> PrepareCut(PreviewDatabase database, NpgsqlConnection connection,
        PinnedContext pin, ImmutableArray<InputFrame> frames, MarketDatesRequest request, CancellationToken ct)
    {
        if (request.Definition is null || pin.Context is not null) return null;
        _ = ValidateRequest(request);
        if (string.IsNullOrWhiteSpace(request.Session))
            throw new MarketDataException("market_dates_input", "Choose a close session explicitly.");
        await SelectedClose.BindSession(connection, database.Manifest.CatalogId, request.Session, ct);
        CustomCurves.Validate(request.Definition);
        return !frames.Any(f => f.Close?.Session == request.Session && f.Close.ReplacedBy is null) ? null : await CalendarReadCut.Resolve(connection, database.Manifest.CatalogId, ct);
    }

    static TimeZoneInfo ValidateRequest(MarketDatesRequest request)
    {
        if (request.Curve is not null && (string.IsNullOrWhiteSpace(request.Curve) || request.Definition is not null))
            throw new MarketDataException("market_dates_input", "Choose one exact curve or one custom definition, or explicitly request workspace dates.");
        if (request.MaximumDates is < 1 or > 128) throw new MarketDataException("market_dates_input", "Request from one to 128 dates explicitly.");
        try { return TimeZoneInfo.FindSystemTimeZoneById(request.TimeZone ?? ""); }
        catch (Exception error) when (error is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
        { throw new TemporalException("time_zone", "Choose an available display time zone explicitly."); }
    }

    internal static async Task<MarketDatesResponse> Read(PreviewDatabase database, NpgsqlConnection connection, PinnedContext pin,
        ImmutableArray<InputFrame> frames, MarketDatesRequest request, CalendarReadCut? cut, CancellationToken ct)
    {
        var zone = ValidateRequest(request);
        frames = await BindSessionCloses(database, connection, pin, frames, request.Session, ct);
        CataloguePublication? catalogue = null;
        PreviewData data;
        if (pin.Frame is { } anchorFrame)
            data = await MarketInputSelection.Root(database, connection, anchorFrame, ct, observationIds: [], includeCalendarDays: request.Definition is null);
        else
        {
            catalogue = await new CatalogueStore(database.Manifest.CatalogId).ReadBound(connection, ct);
            data = await database.Read(connection, ct, ppaBundle: catalogue.RequireRole("primary"), observationIds: [], includeCalendarDays: request.Definition is null);
        }
        var inputs = new MarketDateInputs(database, connection, MarketDateRead.Calendar);
        if (request.Curve is { } code && !data.IsRateCurve(code))
        {
            catalogue ??= await new CatalogueStore(database.Manifest.CatalogId).ReadBound(connection, ct, pin.Frame?.Time.Date);
            if (!catalogue.Curves.Any(curve => curve.Code == code))
            {
                // A legacy root absent from the published catalogue needs a
                // native matrix result before its membership can answer this.
                await inputs.RequireRoot(frames, code, ct);
            }
        }
        var metadata = data;
        Func<InputFrame, CancellationToken, Task> qualify;
        if (request.Definition is { } definition)
        {
            await inputs.PrefetchMatrices(frames, ct);
            if (cut is null) CustomCurves.Validate(definition);
            var contexts = new Dictionary<DateOnly, ScheduleContext>();
            ScheduleContext? knowledge = pin.Context;
            if (knowledge is null && !frames.IsEmpty && (pin.Frame ?? frames.OrderByDescending(frame => frame.At).FirstOrDefault()) is { } anchor)
            {
                // Resolve new graph membership and all samples under one
                // certified cutoff, before reading the graph's source metadata.
                var day = anchor.Time.Date;
                knowledge = (cut ?? throw new InvalidOperationException("A working custom calendar requires a resolved cutoff.")).On(day);
                contexts.Add(day, knowledge);
            }
            async Task<(PreviewData Data, (ImmutableDictionary<string, CurveSourceReference> Sources,
                ImmutableDictionary<string, CalendarReference> Calendars, ImmutableDictionary<string, CurveScheduleReference> Schedules) References)> GraphTerms()
            {
                DateOnly? day = knowledge?.EffectiveOn is { } effective ? DateWorkspace.Date(effective) : null;
                var revision = await CurveVersionInputs.NewGraph(database, connection, definition, day, ct);
                var terms = await MarketInputSelection.ReadTerms(database, connection, revision, ct);
                return (terms, await new CustomCurvesStore(database).References(connection, definition, terms, ct));
            }
            (data, var references) = knowledge is not null && pin.Context is null ? await AtContext(knowledge, GraphTerms) : await GraphTerms();
            metadata = data;
            var period = data.Definitions["revision_periods"].Single();
            var from = DateWorkspace.Date(period.Text("effective_from")); var to = DateWorkspace.Date(period.Text("effective_to"));
            var planningErrors = new Dictionary<Guid, Exception>();
            var retainedSamples = false;
            var exactSeries = new HashSet<Guid>(); var publicationObservations = new HashSet<Guid>();
            var exactSamples = new Dictionary<Guid, PreviewData>();
            // Exact immutable reference calendars stay inside this authorized
            // operation; each candidate still binds and checks its own context.
            var calendarReads = new Dictionary<CalendarReference, ReferenceCalendar>();
            var sampledHistory = data;
            ScheduleContext Context(DateOnly day)
            {
                if (contexts.TryGetValue(day, out var selected)) return selected;
                selected = pin.Context ?? cut!.On(day);
                contexts.Add(day, selected); return selected;
            }
            if (knowledge is not null && request.MaximumDates is null)
            {
                var windows = new HashSet<ObservationWindow>();
                var plannedFrames = new List<(Guid Id, InputFrame Frame)>();
                var bounded = true;
                foreach (var frame in frames)
                {
                    var day = Day(frame);
                    if (day < from || day >= to || pin.Context is { } retained && day != DateWorkspace.Date(retained.EffectiveOn)) continue;
                    var selected = Context(day);
                    try
                    {
                        inputs.RequireMatrix(frame);
                        var planned = await AtContext(selected, async () =>
                        {
                            var projected = await MarketInputSelection.FrameFor(database, connection, data, frame with { ContextId = selected.ContextId }, ct);
                            var demand = await CustomCurves.ObservationDemand(connection, database, definition, data,
                                projected, references.Sources, references.Calendars, references.Schedules, selected, ct, calendarReads);
                            return (Frame: projected, Demand: demand);
                        });
                        plannedFrames.Add((frame.Id, planned.Frame));
                        var demand = planned.Demand;
                        windows.UnionWith(demand.Windows);
                        exactSeries.UnionWith(demand.ExactSeries);
                        publicationObservations.UnionWith(demand.ExactObservations);
                        if (windows.Count > PreviewDatabase.MaximumObservationWindows || publicationObservations.Count > PreviewDatabase.MaximumObservationWindows) { bounded = false; break; }
                    }
                    catch (MarketDataException error) { planningErrors.Add(frame.Id, error); }
                    catch (TemporalException error) { planningErrors.Add(frame.Id, error); }
                }
                if (bounded)
                {
                    var batchContext = plannedFrames.Count == 0 ? knowledge : Context(plannedFrames.Max(p => p.Frame.Time.Date));
                    sampledHistory = windows.Count == 0 && publicationObservations.Count == 0 ? data : await AtContext(batchContext, () => database.ReadObservationWindows(connection, data, [.. windows], ct, [.. publicationObservations]));
                    if (exactSeries.Count > 0) await AtContext(batchContext, async () =>
                    {
                        var index = 0;
                        await foreach (var selected in database.ReadFrameObservations(connection, data, [.. plannedFrames.Select(p => p.Frame)], ObservationReadScope.ExactPins, ct, [.. exactSeries]))
                            exactSamples.Add(plannedFrames[index++].Id, selected);
                        return true;
                    });
                    retainedSamples = true;
                }
            }
            qualify = async (frame, cancellation) =>
            {
                if (planningErrors.TryGetValue(frame.Id, out var error)) throw error;
                if (pin.Context is { } retained)
                {
                    _ = await Evaluate(frame, retained, cancellation); return;
                }
                var day = Day(frame);
                if (knowledge is null || day < from || day >= to)
                    throw new MarketDataException("custom_curve_definition", "The snapshot must lie within its exact source definition's effective period.");
                var selected = Context(day);
                _ = await AtContext(selected, () => Evaluate(frame with { ContextId = selected.ContextId }, selected, cancellation));
            };
            async Task<RecipeResult> Evaluate(InputFrame frame, ScheduleContext selected, CancellationToken cancellation)
            {
                inputs.RequireMatrix(frame);
                frame = await MarketInputSelection.FrameFor(database, connection, data, frame, cancellation);
                var samples = data;
                InputFrame? sourceFrame = null;
                if (retainedSamples)
                {
                    samples = sampledHistory;
                    if (exactSamples.TryGetValue(frame.Id, out var current))
                    {
                        sourceFrame = current.HistoryFrame(frame);
                        samples = sampledHistory.WithObservations([.. sampledHistory.Observations.Concat(current.Observations).DistinctBy(row => row.Id("id"))]);
                    }
                }
                return await CustomCurves.EvaluateDefinition(connection, database, definition, samples, frame,
                    references.Sources, references.Calendars, references.Schedules, selected, cancellation, retainedObservations: retainedSamples, sourceFrame: sourceFrame, calendarReads: calendarReads);
            }
        }
        else
        {
            var candidates = pin.Context is { } retained ? frames.Where(f => Day(f) == DateWorkspace.Date(retained.EffectiveOn)).ToImmutableArray() : frames;
            await inputs.Prepare(candidates, request.Curve is { } requestedCode ? [requestedCode] : null, data, request.MaximumDates is null, ct);
            qualify = async (frame, cancellation) =>
            {
                var qualified = await inputs.Qualified(frame, request.Curve is { } selected ? [selected] : null, cancellation);
                if (qualified.IsEmpty) throw new MarketDataException("market_data_unavailable", "No complete selected curve can be evaluated from this exact snapshot.");
            };
        }
        var available = new List<(string Date, MarketDateFrame Frame)>();
        var unavailable = new List<UnavailableMarketDate>();
        var processed = 0;
        async Task Qualify(InputFrame frame)
        {
            ct.ThrowIfCancellationRequested();
            AsyncReadVisibility.CalendarFrame(frame);
            var businessDate = Day(frame).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var date = businessDate;
            if (pin.Context is { } context && businessDate != context.EffectiveOn)
            { unavailable.Add(new(date, "market_date")); return; }
            try
            {
                await qualify(frame, ct);
                available.Add((date, new(frame.Id, frame.At, frame.Name, businessDate)));
            }
            catch (MarketDataException error) { unavailable.Add(new(date, error.Code)); }
            catch (TemporalException error) { unavailable.Add(new(date, error.Code)); }
        }
        foreach (var batch in CandidateBatches(frames, zone, request.MaximumDates is not null))
        {
            foreach (var frame in batch) { await Qualify(frame); processed++; }
            if (request.MaximumDates is { } maximum && available.Select(item => item.Date).Distinct().Count() >= maximum) break;
        }
        var replaced = await ReplacedCounts(connection, database.Manifest.CatalogId, request.Session, ct);
        // A day whose close in force this reader cannot see is unavailable, never answered with the close it replaced.
        var hidden = await HiddenDays(connection, database.Manifest.CatalogId, request.Session, ct);
        unavailable.AddRange(hidden.Select(day => new UnavailableMarketDate(day, "close_not_visible")));
        var dates = available.GroupBy(row => row.Date, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new MarketDateChoice(group.Key, [.. group.Select(row => row.Frame).OrderBy(frame => frame.At).ThenBy(frame => frame.Id)],
                replaced.GetValueOrDefault(group.Key))).ToImmutableArray();
        var validDates = dates.Select(day => day.Date).ToHashSet(StringComparer.Ordinal);
        await RequireAccess(database, connection, ct, metadata);
        return new(pin.Context, request.Curve, zone.Id, SelectionPolicy, dates,
            [.. unavailable.Where(day => !validDates.Contains(day.Date)).Distinct().OrderBy(day => day.Date, StringComparer.Ordinal).ThenBy(day => day.Reason, StringComparer.Ordinal)],
            dates.IsEmpty ? null : dates[0].Date, dates.IsEmpty ? null : dates[^1].Date)
        { HasMoreCandidates = processed < frames.Length, HiddenDays = [.. hidden] };

        async Task<T> AtContext<T>(ScheduleContext context, Func<Task<T>> read)
        {
            using var evidence = AsyncReadVisibility.AtMarketContext(context);
            await using var binding = await MarketReadBinding.Enter(connection, database.Manifest.CatalogId, pin.Context, context, ct);
            await RequireAccess(database, connection, ct, metadata);
            return await read();
        }
    }
    // Walks the session's closes newest first and stops once every listed curve has one, so a read of current curves touches one close.
    public static async Task<LastClosesResponse> LastCloses(PreviewDatabase database, NpgsqlConnection connection, PinnedContext pin,
        ImmutableArray<InputFrame> frames, LastClosesRequest request, CancellationToken ct)
    {
        frames = await BindSessionCloses(database, connection, pin, frames, request.Session, ct);
        var catalogue = await new CatalogueStore(database.Manifest.CatalogId).ReadBound(connection, ct, pin.Frame?.Time.Date);
        var pending = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in (await new MarketReads(database).Curves(connection, catalogue, pin.Frame, ct)).GroupBy(c => c.Source))
        {
            var codes = source.Select(c => c.Code).ToHashSet(StringComparer.Ordinal);
            pending.UnionWith((await MarketNavigation.ReadCurves(connection, source.Key.Apply(database.Manifest), ct)).Where(c => codes.Contains(c.Code)).Select(c => c.Code));
        }
        var found = ImmutableArray.CreateBuilder<CurveLastClose>();
        // A historical view reads only its own business day, as its calendar does.
        var candidates = pin.Context is { } context ? frames.Where(frame => Day(frame).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) == context.EffectiveOn).ToImmutableArray() : frames;
        var inputs = new MarketDateInputs(database, connection, MarketDateRead.LastCloses);
        await inputs.Prepare(candidates, pending, null, false, ct);
        foreach (var batch in CandidateBatches(candidates, TimeZoneInfo.Utc, limited: true))
        {
            foreach (var frame in batch)
            {
                AsyncReadVisibility.CalendarFrame(frame);
                foreach (var code in await inputs.Qualified(frame, pending, ct))
                {
                    found.Add(new(code, frame.Id, Day(frame).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), frame.At));
                    pending.Remove(code);
                }
            }
            if (pending.Count == 0) break;
        }
        await RequireAccess(database, connection, ct);
        return new(pin.Context, request.Session, [.. found.OrderBy(curve => curve.Curve, StringComparer.Ordinal)]);
    }
    // Only recorded closes of the named session are closes; a day lists the close in force alone (D334).
    static async Task<ImmutableArray<InputFrame>> BindSessionCloses(PreviewDatabase database, NpgsqlConnection connection, PinnedContext pin,
        ImmutableArray<InputFrame> frames, string session, CancellationToken ct)
    {
        if (frames.IsDefault || frames.Length > 128 || frames.Select(frame => frame.Id).Distinct().Count() != frames.Length)
            throw new MarketDataException("market_dates_input", "Supply at most 128 distinct retained snapshot choices.");
        if (string.IsNullOrWhiteSpace(session)) throw new MarketDataException("market_dates_input", "Choose a close session explicitly.");
        ImmutableArray<InputFrame> closes = [.. frames.Where(frame => frame.Close?.Session == session && frame.Close.ReplacedBy is null)];
        foreach (var frame in closes) _ = pin.Require(frame);
        await pin.Bind(connection, database.Manifest.CatalogId, ct);
        await SelectedClose.BindSession(connection, database.Manifest.CatalogId, session, ct);
        await RequireAccess(database, connection, ct);
        return closes;
    }
    static DateOnly Day(InputFrame frame) => frame.Close!.BusinessDate;
    internal static IEnumerable<ImmutableArray<InputFrame>> CandidateBatches(ImmutableArray<InputFrame> frames, TimeZoneInfo zone, bool limited)
    {
        if (!limited) { yield return [.. frames.OrderBy(frame => frame.At).ThenBy(frame => frame.Id)]; yield break; }
        foreach (var day in frames.GroupBy(frame => frame.Close?.BusinessDate ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(frame.At, zone).DateTime)).OrderByDescending(group => group.Key))
            yield return [.. day.OrderByDescending(frame => frame.At).ThenBy(frame => frame.Id)];
    }
    // How many visible recorded closes each business day of the session has beyond its close in force.
    static async Task<Dictionary<string, int>> ReplacedCounts(NpgsqlConnection connection, Guid catalog, string session, CancellationToken ct)
    {
        var rows = await PreviewDatabase.Rows(connection, "SELECT json_build_object('day',business_date,'replaced',count(*)-1)::text FROM market_data.market_closes " +
            "WHERE catalog_id=$1 AND session_code=$2 GROUP BY business_date", [catalog, session], ct);
        return rows.ToDictionary(row => row.Text("day"), row => int.Parse(row.Text("replaced"), CultureInfo.InvariantCulture), StringComparer.Ordinal);
    }
    static async Task<string[]> HiddenDays(NpgsqlConnection connection, Guid catalog, string session, CancellationToken ct)
    {
        // Read the scalar array directly. Projecting an expensive STABLE
        // function through unnest can evaluate it again while planning the SRF.
        await using var command = ScheduleStore.Command(connection, "SELECT coalesce(security.close_session_hidden_days($1,$2),ARRAY[]::date[])", catalog, session);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) throw new PreviewDeniedException();
        return reader.GetFieldValue<DateOnly[]>(0).Select(day => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();
    }
    internal static Func<NpgsqlConnection, CancellationToken, Task> AnswerCheck(PreviewDatabase database,
        PinnedContext pin, ImmutableArray<InputFrame> frames, string session, object answer)
    {
        frames = [.. frames.Where(f => f.Close?.Session == session && f.Close.ReplacedBy is null)];
        var hidden = (answer as MarketDatesResponse)?.HiddenDays;
        return async (current, cancellation) =>
        {
            await pin.Bind(current, database.Manifest.CatalogId, cancellation);
            await SelectedClose.BindSession(current, database.Manifest.CatalogId, session, cancellation);
            if (!frames.IsEmpty)
            {
                // Matrix facts are immutable and were reattested in execution.
                // Header RLS rechecks every close's complete source authority;
                // do not move another full matrix payload through the gate.
                var rows = await PreviewDatabase.Rows(current, "SELECT json_build_object('id',id,'at',at,'day',business_date,'session',session_code,'version',session_version," +
                    "'current',security.close_in_force(catalog_id,session_code,business_date))::text FROM market_data.market_closes WHERE catalog_id=$1 AND id=ANY($2::uuid[])",
                    [database.Manifest.CatalogId, frames.Select(f => f.OriginCloseId!.Value).Distinct().ToArray()], cancellation);
                var headers = rows.ToDictionary(row => row.Id("id"));
                foreach (var frame in frames)
                {
                    if (!headers.TryGetValue(frame.OriginCloseId!.Value, out var row) || row.OptionalId("current") is null) throw new PreviewDeniedException();
                    if (row.Id("current") != frame.OriginCloseId) throw new MarketDataException("close_replaced", "A recorded close has been replaced. Reload the calendar's exact choices.");
                    if (row.Instant("at") != frame.At || DateWorkspace.Date(row.Text("day")) != frame.Time.Date || row.Text("session") != frame.Close!.Session ||
                        int.Parse(row.Text("version"), CultureInfo.InvariantCulture) != frame.Close.SessionVersion) throw new PreviewDeniedException();
                }
            }
            if (hidden is { } days && !days.Order(StringComparer.Ordinal).SequenceEqual((await HiddenDays(current, database.Manifest.CatalogId, session, cancellation)).Order(StringComparer.Ordinal)))
                throw new PreviewDeniedException();
        };
    }
    static async Task RequireAccess(PreviewDatabase database, NpgsqlConnection connection, CancellationToken ct, PreviewData? selected = null)
    {
        var source = selected is null ? (await new CatalogueStore(database.Manifest.CatalogId).ReadBound(connection, ct)).RequireRole("primary") :
            new CatalogueSource(selected.DefinitionRevision.RevisionId, selected.ReferenceRevision.CatalogId, selected.ReferenceRevision.RevisionId);
        await using var command = ScheduleStore.Command(connection, "SELECT security.market_fact_visible($1,$2,NULL) AND security.reference_version_visible($3,$4)",
            database.Manifest.CatalogId, source.DefinitionRevisionId, source.ReferenceCatalogId, source.ReferenceRevisionId);
        if (!Equals(await command.ExecuteScalarAsync(ct), true)) throw new PreviewDeniedException();
    }
    internal static void QualifyCurve(PreviewData data, InputFrame frame, string code, IReadOnlyDictionary<string, RateTenorSource> rateSources)
    {
        if (data.IsRateCurve(code))
        {
            if (data.BuildRates(frame, RateCurveResolver.At(data, frame, code, rateSources.GetValueOrDefault(code) ??
                throw new MarketDataException("rate_definition", "This rate curve's date list is unavailable in this view."))).Values.IsEmpty) throw new MarketDataException("market_data_unavailable", "This exact snapshot has no rate points.");
        }
        else
        {
            var requests = CurveDisplay.LiveRequests(data, frame, code);
            if (requests.IsEmpty) throw new MarketDataException("market_data_unavailable", "This exact snapshot has no eligible live output points.");
            var (build, _) = ValuationStatus.BuildValued(set => data.Model.Build(data.Snapshot(frame), set), requests);
            if (build is null || build.Values.IsEmpty) throw new MarketDataException("market_data_unavailable", "This exact snapshot has no priced live output points.");
        }
    }
}
