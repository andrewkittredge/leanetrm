using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed record PpaRevisionRefusal(string Code, string Message, object Scope, object SelectedBundle, object[] AffectedBindings, [property: System.Text.Json.Serialization.JsonIgnore] Guid[] AuthorityReferences);
internal sealed partial class PpaStore(PreviewDatabase database, TouProductStore products)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private Guid Catalog => database.Manifest.CatalogId;
    private static object Exact(ExactMoney value) => new { numerator = value.Numerator, denominator = value.Denominator };
    private static object Exact(ExactQuantity value) => new { numerator = value.Numerator, denominator = value.Denominator };
    internal static byte[] Response(object value, JsonSerializerOptions? options = null, int maximumBytes = PpaCompiler.MaximumResponseBytes)
    {
        using var stream = new BoundedResponseStream(maximumBytes);
        JsonSerializer.Serialize(stream, value, options ?? Json); return stream.ToArray();
    }
    private sealed class BoundedResponseStream(int maximum) : MemoryStream
    {
        private void Admit(int count) { if (Length + count > maximum) throw PpaCompiler.Error("ppa_limit", "The complete response exceeds the supported byte limit; select fewer detailed periods or an explicit subset."); }
        public override void Write(byte[] buffer, int offset, int count) { Admit(count); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Admit(buffer.Length); base.Write(buffer); }
        public override void WriteByte(byte value) { Admit(1); base.WriteByte(value); }
    }
    internal Guid ReferenceFor(InputFrame frame) => SelectedManifest(frame).ReferenceCatalogId;
    internal Task RecheckRefusal(NpgsqlConnection connection, PpaRevisionRefusal refusal, CancellationToken ct) => Authority(connection, refusal.AuthorityReferences, ct);
    internal async Task Recheck(NpgsqlConnection connection, InputFrame? frame, CancellationToken ct)
    {
        if (frame is null) { await Authority(connection, [], ct); return; }
        var source = await MarketInputSelection.RootSource(database, connection, frame, ct);
        await Authority(connection, [source.ReferenceCatalogId], ct);
        await MarketBundle.Require(connection, source.Apply(database.Manifest), ct);
    }
    internal PreviewManifest SelectedManifest(InputFrame? frame) => (frame?.Source ??
        throw PpaCompiler.Error("market_inputs", "Select an exact market source for this operation.")).Apply(database.Manifest);
    // A read given the context its request already bound (an agent's pinned context, D250) reads under it and captures
    // none; otherwise it captures the page's context at the frame's date and its cutoff.
    internal async Task RecheckScope(NpgsqlConnection connection, InputFrame frame, string knownAt, string scope, Guid[] ids, Guid reference, CancellationToken ct, Guid? bound = null)
    { if (scope != "draft") { var context = bound ?? await Bind(connection, frame, knownAt, ct); if (scope != "books" || ids.Length > 0) await ReadScope(connection, scope, ids, context, frame, false, ct); } await Authority(connection, [reference], ct); }

    private async Task Authority(NpgsqlConnection connection, IEnumerable<Guid> references, CancellationToken ct)
    {
        if (!await PreviewDatabase.HasPermission(connection, "ReadTrades", ct)) throw new PreviewDeniedException();
        await using (var check = ScheduleStore.Command(connection, "SELECT security.trading_access($1,'ReadTrades')", Catalog))
            if (!Equals(await check.ExecuteScalarAsync(ct), true)) throw new PreviewDeniedException();
        foreach (var reference in references.Distinct())
        { await using var check = ScheduleStore.Command(connection, "SELECT security.reference_access($1,'ReadMarketData')", reference); if (!Equals(await check.ExecuteScalarAsync(ct), true)) throw new PreviewDeniedException(); AsyncReadVisibility.ReferenceCatalog(reference); }
    }
    internal async Task<PreviewData> Definitions(NpgsqlConnection connection, InputFrame frame, bool observations, CancellationToken ct) =>
        await MarketInputSelection.Root(database, connection, frame, ct, observationIds: observations ? frame.ObservationIds : [], includeCalendarDays: true);
    internal async Task<(PreviewData Data, InputFrame Frame)> SelectInputs(NpgsqlConnection connection, InputFrame frame, Guid definition, CancellationToken ct)
    {
        var source = await MarketInputSelection.ExactSource(database, connection, definition, ct);
        var data = await database.Read(connection, ct, ppaBundle: source, observationIds: [], includeCalendarDays: true);
        return (data, await MarketInputSelection.FrameFor(database, connection, data, frame, ct));
    }
    private async Task<PreviewData> PhysicalReferences(NpgsqlConnection connection, InputFrame frame, PreviewData data, PpaTermsInput terms, CancellationToken ct)
    {
        var codes = terms.Memberships.Where(m => m.Side.Kind == "energy" && m.Side.Location is not null).Select(m => m.Side.Location!).Distinct().ToArray();
        if (codes.Length == 0) return data;
        var locations = await PreviewDatabase.Rows(connection, """
            SELECT row_to_json(l)::text FROM ref_data.locations l
            WHERE(catalog_id,revision_id)=($1,$2) AND code=ANY($3)
            """, [data.ReferenceRevision.CatalogId, data.ReferenceRevision.RevisionId, codes], ct);
        var references = data.References.SetItem("locations", [.. data.References["locations"].Concat(locations).DistinctBy(l => l.Text("code"))]);
        return new PreviewData(CatalogueSource.From(data).Apply(database.Manifest), data.Definitions, references, data.Observations, database.Calculations) { CalendarDaysRead = data.CalendarDaysRead };
    }
    internal async Task<ImmutableArray<InputFrame>> FramesRead(NpgsqlConnection connection, IEnumerable<InputFrame> frames, CancellationToken ct)
    {
        await Authority(connection, [], ct); var result = ImmutableArray.CreateBuilder<InputFrame>();
        foreach (var frame in frames)
        {
            try
            {
                await Recheck(connection, frame, ct); result.Add(frame);
            }
            catch (PreviewDeniedException) {/* An undiscoverable source is not an offered frame. */}
        }
        return result.ToImmutable();
    }
    internal static PpaFrameChoice[] FrameChoices(IEnumerable<InputFrame> frames) =>
        frames.Select(f => new PpaFrameChoice(f.Id, f.Name, f.At, f.BusinessDate, f.ContextId, f.OriginCloseId, f.Close, f.PpaBundle)).ToArray();
    internal async Task<object> CatalogRead(NpgsqlConnection connection, InputFrame frame, CancellationToken ct)
    {
        var choice = frame.PpaBundle ?? (await new CatalogueStore(Catalog).ReadBound(connection, ct, frame.Time.Date)).RequireRole("ppa");
        var input = await SelectInputs(connection, frame, choice.DefinitionRevisionId, ct); frame = input.Frame; var data = input.Data;
        if (CatalogueSource.From(data) != choice) throw PpaCompiler.Error("ppa_reference_revision", "The selected PPA source has different exact references.");
        await Authority(connection, [data.ReferenceRevision.CatalogId], ct);
        var physicalLocations = await PreviewDatabase.Rows(connection,
            "SELECT row_to_json(l)::text FROM ref_data.locations l WHERE(catalog_id,revision_id)=($1,$2) ORDER BY name,code",
            [data.ReferenceRevision.CatalogId, data.ReferenceRevision.RevisionId], ct);
        await using var now = ScheduleStore.Command(connection, "SELECT clock_timestamp()");
        var knownAt = new DateTimeOffset((DateTime)(await now.ExecuteScalarAsync(ct))!, TimeSpan.Zero);
        var knowledge = await Bind(connection, frame, knownAt.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", System.Globalization.CultureInfo.InvariantCulture), ct);
        await using var choices = ScheduleStore.Command(connection, "SELECT security.ppa_authoring_directory($1,$2,$3)::text", Catalog, knowledge, frame.At);
        var directory = JsonSerializer.Deserialize<JsonElement>((string)(await choices.ExecuteScalarAsync(ct))!);
        var touVersions = (await products.Read(connection, ct)).Where(v => v.State == "published" && v.Clock.CatalogId == data.ReferenceRevision.CatalogId && v.Clock.RevisionId == data.ReferenceRevision.RevisionId).ToArray();
        return new
        {
            implementation = PpaCapabilities.Version,
            definitions = data.DefinitionRevision,
            reference = data.ReferenceRevision,
            knownAt,
            sideCalendars = await SideCalendarPolicies.Catalog(connection, ct),
            authoringContext = new { knowledgeContext = knowledge, knownAt, effectiveAt = frame.At },
            references = PpaUiCatalog.References(data, physicalLocations, await IndexDisplayNames.Read(connection, IndexDisplayNames.Keys(data), ct)),
            definitionsMetadata = PpaUiCatalog.Definitions(data),
            compositionTemplates = PpaUiCatalog.Compositions,
            authoringPolicies = PpaUiCatalog.Policies,
            unsupportedFeatures = PpaUiCatalog.UnsupportedFeatures,
            settlementPreview = SettlementPreview.Capabilities,
            breakEven = PpaBreakEvenStore.Capabilities,
            touVersions,
            contextTouVersions = ContextVersions.Latest(await PpaReads.Tou(connection, data, frame, knowledge, [], ct), v => v.Id, v => v.Version),
            limits = new { members = PpaCompiler.MaximumMembers, slotOrdinalMax = PpaCapabilities.MaximumSlotOrdinal, assets = PpaCompiler.MaximumAssets, bindings = PpaCompiler.MaximumBindings, requestRows = PpaCompiler.MaximumRequestRows, preparationCells = PpaCompiler.MaximumPreparationCells, detailRows = PpaCompiler.MaximumDetailRows, responseBytes = PpaCompiler.MaximumResponseBytes, retainedScheduleEntities = RetainedScheduleLimits.MaximumEntities, hourlyMonths = 360, quarterHourMonths = 120, deadlineSeconds = 20 },
            compositions = new[] { "fixed_physical", "indexed_physical", "virtual_fixed_for_floating", "basis_cash", "capacity_agreement" },
            roles = Enum.GetValues<PpaRole>().Select(PpaCompiler.Role).ToArray(),
            quantityKinds = new[] { "volume", "profile", "slots", "accredited" },
            priceKinds = new[] { "flat", "escalated", "stepped", "indexed" },
            cadences = new[] { 15, 60 },
            policies = new { coverage = "ppa_coverage_v1", amendment = "segment_boundary_v2", normalization = "contract_mw_of_capacity_in_force_v1", revision = "exact_bundle_whole_operation_v1", pendingActuals = new[] { "require_actuals_v1", "estimate_until_actual_v1" }, primaryMeasure = "ValueExcludingOverdue", capacityPricing = "whole_operating_month_v1" },
            paymentOptions = SwapPaymentOptions.Catalog,
            books = directory.GetProperty("books"),
            legalEntities = directory.GetProperty("legalEntities"),
            counterparties = directory.GetProperty("counterparties"),
            assets = data.Definitions["generation_assets"].Select(a => a.Text("code")).ToArray(),
            sources = data.Definitions["volume_sources"].Select(a => a.Text("code")).ToArray()
        };
    }
    internal async Task<object> Validate(NpgsqlConnection connection, InputFrame frame, PpaValidateRequest request, CancellationToken ct, PpaWriteRequest? booking = null, string? action = null)
    {
        PpaCompiler.PreflightWork([(request.Terms, request.CoverageFrom, request.CoverageTo, "draft")]);
        var selected = await SelectInputs(connection, frame, request.Terms.DefinitionRevisionId, ct); frame = selected.Frame; var data = selected.Data;
        data = await PhysicalReferences(connection, frame, data, request.Terms, ct);
        data = await SideCalendarPolicies.Prepare(connection, data, request.Terms.Memberships.Select(m => m.Side.CalendarPolicy), ct);
        var i = PpaCompiler.Compile(data, request.Terms, await products.Read(connection, ct), await PpaCompiler.ReadQuantityTypes(connection, data, request.Terms, ct)); var mw = PpaCompiler.Mw(request.Quantity); await PpaCompiler.ValidateDefinitions(connection, data, i, ct);
        var coverage = PpaCompiler.Coverage(i, PpaQuantitiesStore.Clock(data, i.Delivery.Clock.Code), request.CoverageFrom, request.CoverageTo);
        if (booking is not null) RequireAdmission(frame, booking, action!, i, PpaQuantitiesStore.Clock(data, i.Delivery.Clock.Code), coverage);
        PpaCompiler.Work([(i, coverage)], [], i => PpaQuantitiesStore.Clock(data, i.Delivery.Clock.Code)); await Authority(connection, [i.Reference.CatalogId], ct);
        return new
        {
            implementation = PpaCapabilities.Version,
            capability = i.Capability,
            identity = DefinitionIdentity.For(i).Digest,
            sideIdentities = i.Memberships.Select(m => new { role = PpaCompiler.Role(m.Slot.Role), m.Slot.Ordinal, identity = DefinitionIdentity.For(m.Side).Digest }),
            definitions = i.Definitions,
            reference = i.Reference,
            quantity = mw.ToString(),
            coverage,
            terms = request.Terms
        };
    }
    internal async Task<RetainedScheduleTerms> PrepareScheduleTerms(NpgsqlConnection connection, InputFrame frame, PpaWriteRequest request, string action, CancellationToken ct)
    {
        await RetainedScheduleStore.RequireOperationProduct(connection, Catalog, request.OperationId, true, ct);
        var input = request.Terms ?? throw PpaCompiler.Error("ppa_term", "Retaining a schedule requires complete immutable instrument terms.");
        PpaCompiler.PreflightWork([(input,request.CoverageFrom??throw PpaCompiler.Error("ppa_coverage","Supply explicit booking coverage."),
            request.CoverageTo??throw PpaCompiler.Error("ppa_coverage","Supply explicit booking coverage."),"booking")]);
        var selected = await SelectInputs(connection, frame, input.DefinitionRevisionId, ct); frame = selected.Frame; var data = selected.Data;
        data = await PhysicalReferences(connection, frame, data, input, ct);
        data = await SideCalendarPolicies.Prepare(connection, data, input.Memberships.Select(m => m.Side.CalendarPolicy), ct);
        RetainedScheduleLimits.RequireFullPreparation(input, PpaQuantitiesStore.Clock(data, input.Delivery.Clock));
        var instrument = PpaCompiler.Compile(data, input, await products.Read(connection, ct), await PpaCompiler.ReadQuantityTypes(connection, data, input, ct));
        await PpaCompiler.ValidateDefinitions(connection, data, instrument, ct);
        var clock = PpaQuantitiesStore.Clock(data, instrument.Delivery.Clock.Code);
        RequireAdmission(frame, request, action, instrument, clock, PpaCompiler.Coverage(instrument, clock, request.CoverageFrom, request.CoverageTo));
        await Authority(connection, [data.ReferenceRevision.CatalogId], ct);
        return new(data.DefinitionRevision, data.ReferenceRevision, instrument);
    }
    internal const string InTermFixedPower = "in_term_fixed_power_contractual_v1";
    internal const string InTermShapedPower = "in_term_shaped_power_contractual_v1";
    internal static bool InTermAdmission(PpaWriteRequest request, string action)
    {
        if (request.Admission.ValueKind == JsonValueKind.Undefined) return false;
        if (request.Admission.ValueKind != JsonValueKind.String || request.Admission.GetString() is not (InTermFixedPower or InTermShapedPower) || action != "booked")
            throw PpaCompiler.Error("ppa_admission", "Choose the explicit supported admission only for a new in-term fixed power trade.");
        return true;
    }
    internal static void RequireAdmission(InputFrame frame, PpaWriteRequest request, string action, PpaInstrument instrument, PowerClock clock, DeliveryCoverage coverage)
    {
        if (!InTermAdmission(request, action)) return;
        var profiles = instrument.Memberships.Select(m => m.Side.Terms.Quantity).OfType<ProfileQuantity>().ToArray();
        if (profiles.Length != 1 || (request.Admission.GetString() == InTermShapedPower) == profiles[0].HourlyFactors.IsDefaultOrEmpty)
            throw PpaCompiler.Error("ppa_admission", "Select the explicit hourly-shaped admission only with its immutable contractual profile; the original admission remains flat.");
        var payment = new PpaPaymentInput("monthly", "day_of_following_month", null, 10, null, "reject", "unadjusted", null, PaymentRule.Implementation);
        if (instrument.Capability != "fixed_physical" || instrument.Discounting || instrument.Memberships.Length != 2 ||
            instrument.Memberships.Single(m => m.Side is PowerPhysicalSide).Side.Terms.Quantity is not ProfileQuantity ||
            instrument.Memberships.Single(m => m.Side is FixedSide).Side is not FixedSide { Price: FlatPrice } ||
            instrument.Delivery.IntervalMinutes != 60 || instrument.Delivery.From.Day != 1 || instrument.Delivery.To != instrument.Delivery.From.AddMonths(1) ||
            coverage.From != clock.StartOfDay(instrument.Delivery.From).ToUniversalTime() || coverage.To != clock.StartOfDay(instrument.Delivery.To).ToUniversalTime() ||
            coverage.From >= frame.At || coverage.To <= frame.At || instrument.NormalizationAssets.Length != 0 ||
            request.Terms!.Memberships.Any(m => m.Side.PaymentRule != payment) ||
            instrument.Memberships.Any(m => new DateTimeOffset(m.Side.Terms.DateRule.Generate(instrument.Delivery.From, instrument.Delivery.To)
                .Date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) <= frame.At))
            throw PpaCompiler.Error("ppa_admission", "In-term power admission requires a full active month, hourly contractual MW, fixed consideration and future payment dates.");
    }
    internal static object BookingCommand(InputFrame frame, PpaWriteRequest request, string action)
    {
        var legacy = new
        {
            action,
            request.SnapshotId,
            request.TradeId,
            request.ExpectedRevision,
            request.BookId,
            valuationAt = frame.At,
            effectiveAt = frame.At,
            boundaryAt = request.BoundaryAt,
            request.CoverageFrom,
            request.CoverageTo,
            request.Quantity,
            request.Reason,
            request.Memo,
            request.Booking,
            request.Terms
        };
        if (!InTermAdmission(request, action)) return legacy;
        var command = JsonSerializer.SerializeToNode(legacy, Json)!; command["admission"] = request.Admission.GetString(); return command;
    }

    // Booking alone compares the persisted terms with the executable identity.
    // This is deliberately outside every valuation and risk read path.
    internal async Task VerifyPublishedPrograms(NpgsqlConnection connection, InputFrame frame, Guid operation, Guid instrument, CancellationToken ct)
    {
        var envelope = await StoredTerms(connection, instrument, ct);
        var input = envelope.GetProperty("terms").Deserialize<PpaTermsInput>(Json)!;
        var ids = envelope.GetProperty("sideIds").EnumerateArray().ToDictionary(
            row => new SideSlot(PpaCompiler.Role(row.Text("role")), row.GetProperty("ordinal").GetInt32()), row => row.Id("sideId"));
        var selected = await SelectInputs(connection, frame, input.DefinitionRevisionId, ct); frame = selected.Frame; var data = selected.Data;
        var programs = new List<RetainedPublicationIdentity>();
        await using (var command = ScheduleStore.Command(connection,
            "SELECT * FROM security.read_ppa_publication_identities($1,$2,$3)", Catalog, operation, instrument))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct)) programs.Add(new(reader.GetInt32(0), reader.GetGuid(1), reader.GetString(2), reader.GetString(3)));
        input = SideCalendarPolicies.Retain(input, slot => programs.Single(p => p.SideId == ids[slot]).EconomicIdentity);
        var actual = PpaCompiler.Compile(data, input, await products.Read(connection, ct),
            await PpaCompiler.ReadQuantityTypes(connection, data, input, ct), instrument, ids);
        RetainedSchedulePublication.Require(actual.Sides.Select(member => member.Side).ToArray(), programs);
        await Authority(connection, [actual.Reference.CatalogId], ct);
    }

    internal async Task<object> Save(NpgsqlConnection connection, InputFrame frame, PpaWriteRequest request, string action, CancellationToken ct)
    {
        _ = InTermAdmission(request, action);
        if (action != "terminated")
        {
            if (request.Terms is null) throw PpaCompiler.Error("ppa_term", "Booking and amendment require complete instrument terms.");
            if (action == "amended" && await AmendmentRefusal(connection, frame, request, ct) is { } refusal) return refusal;
            await Validate(connection, frame, new(request.SnapshotId, request.Terms, request.Quantity ?? "", request.CoverageFrom ?? "", request.CoverageTo ?? ""), ct, request, action);
        }
        else if (request.Terms is not null || request.Quantity is not null || request.CoverageFrom is not null || request.CoverageTo is not null)
            throw PpaCompiler.Error("ppa_amendment", "Termination carries no replacement terms or quantity.");
        var payload = JsonSerializer.Serialize(BookingCommand(frame, request, action), Json);
        await using var command = ScheduleStore.Command(connection, "SELECT security.save_ppa_booking($1,$2,$3::jsonb)::text", Catalog, request.OperationId, payload);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }
    internal async Task<PpaRevisionRefusal?> AmendmentRefusal(NpgsqlConnection connection, InputFrame frame, PpaWriteRequest request, CancellationToken ct)
    {
        if (request.TradeId is not { } trade || request.Terms is not { } terms) return null;
        var store = new KnowledgeResolver(Catalog);
        var current = frame.ContextId is { } selected ? await store.Read(connection, selected, ct) :
            await store.Source(connection, new(frame.Time.Date.ToString("yyyy-MM-dd"), null, "current"), ct);
        var scope = await ReadScope(connection, "trades", [trade], current.Context.ContextId!.Value, frame, false, ct);
        await Authority(connection, Rows(scope, "heads").Select(r => r.Id("reference_catalog_id")).Append(terms.ReferenceCatalogId), ct);
        return await RevisionRefusal(connection, Rows(scope, "bindings"), terms.DefinitionRevisionId, terms.ReferenceCatalogId, terms.ReferenceRevisionId,
            new { scope = "amendment", selectedIds = new[] { trade }, explicitSubset = true }, ct);
    }
    internal async Task RecheckWrite(NpgsqlConnection connection, InputFrame frame, PpaWriteRequest request, CancellationToken ct)
    {
        await Status(connection, request.OperationId, ct);
        if (request.TradeId is { } trade)
        {
            await using var scope = ScheduleStore.Command(connection, "SELECT security.ppa_current_head($1,$2)", Catalog, trade);
            await scope.ExecuteScalarAsync(ct);
        }
        if (request.Terms is { } terms) await Authority(connection, [terms.ReferenceCatalogId], ct);
    }
    internal async Task<object> Status(NpgsqlConnection connection, Guid operation, CancellationToken ct)
    {
        if (operation == Guid.Empty) throw PpaCompiler.Error("ppa_input", "Supply the original operation identity.");
        await using var command = ScheduleStore.Command(connection, "SELECT security.ppa_operation_status($1,$2)::text", Catalog, operation);
        return await command.ExecuteScalarAsync(ct) is string text ? JsonSerializer.Deserialize<JsonElement>(text) : new { operationId = operation, status = "not_found" };
    }
    internal async Task<Guid> Bind(NpgsqlConnection connection, InputFrame frame, string cutoff, CancellationToken ct)
    {
        var known = await PpaQuantitiesStore.KnownAt(connection, cutoff, ct);
        var context = await new KnowledgeResolver(Catalog).Source(connection, new(frame.Time.Date.ToString("yyyy-MM-dd"), known.ToString("O"), "at"), ct);
        return context.Context.ContextId!.Value;
    }
    internal async Task<JsonElement> ReadScope(NpgsqlConnection connection, string scope, Guid[] ids, Guid context, InputFrame frame, bool history, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT security.ppa_read_scope($1,$2,$3::uuid[],$4,$5,$6)::text", Catalog, scope, ids, context, frame.At, history);
        return JsonSerializer.Deserialize<JsonElement>((string)(await command.ExecuteScalarAsync(ct))!);
    }
    private static ImmutableArray<JsonElement> Rows(JsonElement scope, string name) => [.. scope.GetProperty(name).EnumerateArray()];
    // Editable MW values must never pass through a browser JSON number.
    private static object BindingRow(JsonElement row) => row.EnumerateObject().ToDictionary(p => p.Name,
        p => p.Name == "quantity" ? JsonSerializer.SerializeToElement(row.Text("quantity")) : p.Value);
    internal async Task<JsonElement> StoredTerms(NpgsqlConnection connection, Guid instrument, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection, "SELECT security.read_ppa_terms($1,$2)::text", Catalog, instrument);
        return await command.ExecuteScalarAsync(ct) is string text ? JsonSerializer.Deserialize<JsonElement>(text) : throw new PreviewDeniedException();
    }
    internal async Task<object> Editor(NpgsqlConnection connection, InputFrame frame, PpaEditorRequest request, CancellationToken ct, Guid? bound = null)
    {
        var context = bound ?? await Bind(connection, frame, request.KnownAt, ct); var scope = await ReadScope(connection, "trades", [request.TradeId], context, frame, true, ct); var heads = Rows(scope, "heads"); var bindings = Rows(scope, "bindings");
        var history = Rows(scope, "history"); var references = history.Select(r => r.Id("reference_catalog_id")).ToArray();
        await Authority(connection, references, ct);
        // Complete history comes from the same trusted scope and certified cutoff;
        // actor-owned operation recovery remains a separate authorization contract.
        var historical = Rows(scope, "historicalBindings");
        var instruments = bindings.Select(r => r.Id("instrument_id")).Concat(historical.Select(r => r.Id("instrument_id"))).ToHashSet();
        var revisionBindings = history.Select(revision => new
        {
            revision = revision.GetProperty("revision").GetInt32(),
            operationId = revision.Id("operation_id"),
            bindings = historical.Where(b => b.GetProperty("revision").GetInt32() == revision.GetProperty("revision").GetInt32()).Select(b => new
            {
                bindingId = b.Id("binding_id"),
                instrumentId = b.Id("instrument_id"),
                coverageFrom = b.Instant("coverage_from"),
                coverageTo = b.Instant("coverage_to"),
                quantity = b.Text("quantity")
            }).ToArray()
        }).ToArray();
        var terms = new List<JsonElement>(); foreach (var id in instruments.Order()) terms.Add(await StoredTerms(connection, id, ct));
        await Authority(connection, heads.Select(r => r.Id("reference_catalog_id")), ct);
        var currencyKeys = terms.Select(t => t.GetProperty("terms")).Select(t => new ReferenceKey(new(t.Id("referenceCatalogId"), t.Id("referenceRevisionId")), t.Text("currency"))).Distinct().ToArray();
        var labels = await ReferenceDisplay.Read(connection, [], ct, currencyKeys);
        return new
        {
            tradeId = request.TradeId,
            knowledgeContext = context,
            knownAt = request.KnownAt,
            head = heads.Single(),
            bindings = bindings.Select(BindingRow).ToArray(),
            instruments = terms,
            history,
            revisionBindings,
            currencyLabels = currencyKeys.Select(reference => new { reference, label = labels.Currency(reference) })
        };
    }
    internal async Task<object> Directory(NpgsqlConnection connection, InputFrame frame, PpaDirectoryRequest request, CancellationToken ct, Guid? bound = null)
    {
        if (request.Offset < 0 || request.Limit is < 1 or > 64) throw PpaCompiler.Error("ppa_limit", "Directory pages require an explicit limit of 1 through 64 and a nonnegative offset.");
        if (request.BookIds is null || request.BookIds.Length > PpaCompiler.MaximumBindings || request.BookIds.Any(id => id == Guid.Empty) || request.BookIds.Distinct().Count() != request.BookIds.Length)
            throw PpaCompiler.Error("ppa_scope", "Select distinct explicit books within the supported scope.");
        var context = bound ?? await Bind(connection, frame, request.KnownAt, ct);
        var scope = request.BookIds.Length == 0 ? (JsonElement?)null : await ReadScope(connection, "books", request.BookIds, context, frame, false, ct);
        var heads = scope is { } result ? Rows(result, "heads") : []; var allBindings = scope is { } retained ? Rows(retained, "bindings") : [];
        await Authority(connection, heads.Select(r => r.Id("reference_catalog_id")).Append(ReferenceFor(frame)), ct);
        var page = heads.Skip(request.Offset).Take(request.Limit).ToArray(); var trades = page.Select(h => h.Id("trade_id")).ToHashSet();
        return new { scope = new { product = "ppa", scope = "books", selectedIds = request.BookIds, explicitSubset = false }, request.SnapshotId, knowledgeContext = context, request.KnownAt, total = heads.Length, request.Offset, request.Limit, heads = page, bindings = allBindings.Where(b => trades.Contains(b.Id("trade_id"))).Select(BindingRow).ToArray() };
    }
    internal Task<object> Inspect(NpgsqlConnection connection, InputFrame frame, PpaInspectRequest request, CancellationToken ct)
    {
        if (request.Offset < 0 || request.Limit is < 1 or > 128) throw PpaCompiler.Error("ppa_limit", "Schedule inspection requires an explicit page of 1 through 128 rows.");
        var stored = request.Preview is { Scope: "trades", SelectedIds: { Length: 1 }, DetailMonths: { Length: 1 } } && request.BindingId is { } binding && binding != Guid.Empty && request.SideId is { } side && side != Guid.Empty && request.DraftSide is null;
        var draft = request.Preview is { Scope: "draft", DetailMonths: { Length: 1 }, Terms: not null } && request.BindingId is null && request.SideId is null && request.DraftSide is not null;
        if (!stored && !draft) throw PpaCompiler.Error("ppa_scope", "Inspect one retained binding and Side, or an explicit draft Side role and ordinal, for one detail month.");
        return Preview(connection, frame, request.Preview, ct, request);
    }
    internal async Task<object> Legs(NpgsqlConnection connection, InputFrame frame, PpaLegsRequest request, CancellationToken ct)
    {
        if (request.Offset < 0 || request.Limit is < 1 or > 64) throw PpaCompiler.Error("ppa_limit", "Leg inspection uses an explicit page of at most 64 bindings.");
        var context = await Bind(connection, frame, request.KnownAt, ct); var scope = await ReadScope(connection, "trades", [request.TradeId], context, frame, false, ct); var heads = Rows(scope, "heads"); var bindings = Rows(scope, "bindings");
        var selected = bindings.Skip(request.Offset).Take(request.Limit).ToArray(); var terms = new List<JsonElement>(); foreach (var id in selected.Select(r => r.Id("instrument_id")).Distinct()) terms.Add(await StoredTerms(connection, id, ct));
        await Authority(connection, heads.Select(r => r.Id("reference_catalog_id")), ct); return new { tradeId = request.TradeId, knowledgeContext = context, total = bindings.Length, request.Offset, request.Limit, bindings = selected.Select(BindingRow).ToArray(), instruments = terms };
    }
    private async Task<PpaRevisionRefusal?> RevisionRefusal(NpgsqlConnection connection, IEnumerable<JsonElement> bindings, Guid definition, Guid referenceCatalog, Guid referenceRevision, object scope, CancellationToken ct)
    {
        var declared = await PreviewDatabase.Rows(connection, "SELECT row_to_json(r)::text FROM market_data.revisions r WHERE catalog_id=$1 AND id=$2 AND state='sealed'", [Catalog, definition], ct);
        if (declared.Length > 0) await Authority(connection, [declared[0].Id("reference_catalog_id")], ct);
        var associationMismatch = declared.Length > 0 && (declared[0].Id("reference_catalog_id") != referenceCatalog || declared[0].Id("reference_revision_id") != referenceRevision);
        var mismatch = bindings.Where(b => b.Id("definition_revision_id") != definition || b.Id("reference_catalog_id") != referenceCatalog || b.Id("reference_revision_id") != referenceRevision || associationMismatch).OrderBy(b => b.Id("trade_id")).ThenBy(b => b.Id("binding_id")).ToArray();
        if (mismatch.Length == 0) return null;
        return new(mismatch.Any(b => b.Id("definition_revision_id") != definition) ? "ppa_definition_revision" : "ppa_reference_revision",
            "The complete selected scope requires incompatible exact revision pins; no valuation or mutation was performed.", scope,
            new { definitionRevisionId = definition, referenceCatalogId = referenceCatalog, referenceRevisionId = referenceRevision },
            mismatch.Select(b => (object)new
            {
                tradeId = b.Id("trade_id"),
                bindingId = b.Id("binding_id"),
                definitionRevisionId = b.Id("definition_revision_id"),
                referenceCatalogId = b.Id("reference_catalog_id"),
                referenceRevisionId = b.Id("reference_revision_id"),
                reasons = new[] { b.Id("definition_revision_id") != definition ? "ppa_definition_revision" : null, b.Id("reference_catalog_id") != referenceCatalog || b.Id("reference_revision_id") != referenceRevision || associationMismatch ? "ppa_reference_revision" : null }.Where(r => r is not null).ToArray(),
                reason = b.Id("definition_revision_id") != definition ? "ppa_definition_revision" : "ppa_reference_revision"
            }).ToArray(),
            mismatch.Select(b => b.Id("reference_catalog_id")).Concat(declared.Select(r => r.Id("reference_catalog_id"))).Append(referenceCatalog).Distinct().ToArray());
    }
    internal async Task<object> Preview(NpgsqlConnection connection, InputFrame frame, PpaPreviewRequest request, CancellationToken ct, PpaInspectRequest? inspection = null, Guid? retainedContext = null, Action<Guid, InstrumentValuation, ExactDecimal>? inspectValues = null,
        Action<PpaPrepared, ImmutableArray<PpaBinding>, ImmutableArray<ValueMeasureSet>>? capture = null, SchedulePivotSpec? pivotSpec = null)
    {
        var watch = Stopwatch.StartNew(); var allocated = GC.GetTotalAllocatedBytes(false); var process = Process.GetCurrentProcess();
        if (request.SelectedIds is null || request.DetailMonths is null || request.DetailMonths.Length > 12 || request.DetailMonths.Distinct().Count() != request.DetailMonths.Length) throw PpaCompiler.Error("ppa_limit", "Supply bounded explicit selection and detail arrays.");
        var detail = request.DetailMonths.Select(PpaCompiler.Day).ToImmutableHashSet(); if (detail.Any(d => d.Day != 1)) throw PpaCompiler.Error("ppa_term", "Detail periods are first-of-month dates.");
        if (request.Scope == "draft")
        { if (request.SelectedIds.Length != 0 || request.ExplicitSubset || request.Terms is null || request.Quantity is null || request.CoverageFrom is null || request.CoverageTo is null) throw PpaCompiler.Error("ppa_scope", "A draft requires terms and coverage without stored selections."); PpaCompiler.PreflightWork([(request.Terms, request.CoverageFrom, request.CoverageTo, "draft")]); }
        else if (request.Scope is not ("trades" or "books") || request.ExplicitSubset != (request.Scope == "trades") || request.Terms is not null || request.Quantity is not null || request.CoverageFrom is not null || request.CoverageTo is not null)
            throw PpaCompiler.Error("ppa_scope", "Select complete books or an explicitly labelled trade subset, without draft terms.");
        var known = await PpaQuantitiesStore.KnownAt(connection, request.KnownAt, ct); var pending = PpaQuantitiesStore.Policy(request.PendingActuals);
        var knowledge = retainedContext ?? await Bind(connection, frame, request.KnownAt, ct);
        if (retainedContext is not null)
        {
            var bound = (await new KnowledgeResolver(Catalog).Read(connection, knowledge, ct)).Context;
            if (frame.ContextId != knowledge || SchedulePreview.ParseAt(bound.KnownAt) != known) throw PpaCompiler.Error("ppa_context", "Use the exact retained frame context and its resolved cutoff.");
        }
        var scope = request.Scope == "draft" ? (JsonElement?)null : await ReadScope(connection, request.Scope, request.SelectedIds, knowledge, frame, false, ct);
        var heads = scope is { } h ? Rows(h, "heads") : ImmutableArray<JsonElement>.Empty;
        var stored = scope is { } storedScope ? Rows(storedScope, "bindings") : ImmutableArray<JsonElement>.Empty;
        await Authority(connection, heads.Select(r => r.Id("reference_catalog_id")).Append(request.ReferenceCatalogId), ct);
        var refusal = await RevisionRefusal(connection, stored, request.DefinitionRevisionId, request.ReferenceCatalogId, request.ReferenceRevisionId, new { request.Scope, request.SelectedIds, request.ExplicitSubset }, ct);
        if (refusal is not null) return refusal;
        var envelopes = new Dictionary<Guid, JsonElement>();
        foreach (var id in stored.Select(r => r.Id("instrument_id")).Distinct()) envelopes.Add(id, await StoredTerms(connection, id, ct));
        if (inspection is { DraftSide: null })
        {
            var binding = stored.SingleOrDefault(b => b.Id("binding_id") == inspection.BindingId);
            if (binding.ValueKind == JsonValueKind.Undefined || !envelopes[binding.Id("instrument_id")].GetProperty("sideIds").EnumerateArray().Any(s => s.Id("sideId") == inspection.SideId))
                throw PpaCompiler.Error("ppa_scope", "The inspected binding and side must belong to the complete authorized selection.");
        }
        PpaCompiler.PreflightWork(stored.Select(r => (envelopes[r.Id("instrument_id")].GetProperty("terms").Deserialize<PpaTermsInput>(Json)!, r.Text("coverage_from"), r.Text("coverage_to"), r.Id("instrument_id").ToString())));
        var market = await SelectInputs(connection, frame, request.DefinitionRevisionId, ct); frame = market.Frame; var data = market.Data;
        var selectedBundle = SelectedManifest(frame);
        if (selectedBundle.RevisionId != request.DefinitionRevisionId) throw PpaCompiler.Error("ppa_definition_revision", "This frame does not declare the requested exact PPA definition bundle.");
        if (selectedBundle.ReferenceCatalogId != request.ReferenceCatalogId || selectedBundle.ReferenceRevisionId != request.ReferenceRevisionId) throw PpaCompiler.Error("ppa_reference_revision", "This frame does not declare the requested exact PPA reference bundle.");
        await PpaReads.RequireMarket(connection, Catalog, request.DefinitionRevisionId, request.ReferenceCatalogId, request.ReferenceRevisionId, frame, knowledge, ct);
        if (data.DefinitionRevision.RevisionId != request.DefinitionRevisionId) throw PpaCompiler.Error("ppa_definition_revision", "This frame does not declare the requested exact PPA definition bundle.");
        if (data.ReferenceRevision != new ReferenceRevision(request.ReferenceCatalogId, request.ReferenceRevisionId)) throw PpaCompiler.Error("ppa_reference_revision", "This frame does not declare the requested exact PPA reference bundle.");
        var tou = await PpaReads.Tou(connection, data, frame, knowledge, request.Scope == "draft" ? [request.Terms!] : envelopes.Values.Select(e => e.GetProperty("terms").Deserialize<PpaTermsInput>(Json)!), ct); var bindings = ImmutableArray.CreateBuilder<PpaBinding>();
        if (request.Scope == "draft")
        {
            data = await PhysicalReferences(connection, frame, data, request.Terms!, ct);
            data = await SideCalendarPolicies.Prepare(connection, data, request.Terms!.Memberships.Select(m => m.Side.CalendarPolicy), ct);
            var i = PpaCompiler.Compile(data, request.Terms!, tou, await PpaCompiler.ReadQuantityTypes(connection, data, request.Terms!, ct)); var coverage = PpaCompiler.Coverage(i, PpaQuantitiesStore.Clock(data, i.Delivery.Clock.Code), request.CoverageFrom, request.CoverageTo);
            bindings.Add(new(null, null, Guid.NewGuid(), i, coverage, PpaCompiler.Mw(request.Quantity)));
        }
        else
        {
            var instruments = new Dictionary<Guid, PpaInstrument>();
            var retained = new RetainedScheduleStore(database);
            foreach (var row in stored)
            {
                var id = row.Id("instrument_id"); if (!instruments.TryGetValue(id, out var i))
                {
                    var envelope = envelopes[id]; var input = envelope.GetProperty("terms").Deserialize<PpaTermsInput>(Json)!;
                    var sides = envelope.GetProperty("sideIds").EnumerateArray().ToDictionary(s => new SideSlot(PpaCompiler.Role(s.Text("role")), s.GetProperty("ordinal").GetInt32()), s => s.Id("sideId"));
                    var programs = await retained.LoadPrograms(connection, id, knowledge, frame.At, ct);
                    input = SideCalendarPolicies.Retain(input, slot => programs.Single(p => p.SideId == sides[slot]).Identity.EconomicIdentity);
                    i = PpaCompiler.Compile(data, input, tou, await PpaCompiler.ReadQuantityTypes(connection, data, input, ct), id, sides);
                    i = RetainedSideSchedules.Attach(i, await retained.Load(connection, id, knowledge, frame.At, ct));
                    instruments.Add(id, i);
                }
                bindings.Add(new(row.Id("trade_id"), row.GetProperty("revision").GetInt32(), row.Id("binding_id"), i, new(row.Instant("coverage_from"), row.Instant("coverage_to")), row.Number("quantity")));
            }
        }
        var pivot = pivotSpec is null ? null : new SchedulePivot(pivotSpec, PivotDimensions, SideSchedulePivot.Measures);
        var selected = bindings.ToImmutable(); foreach (var instrument in selected.Select(b => b.Instrument).DistinctBy(i => i.Id)) await PpaCompiler.ValidateDefinitions(connection, data, instrument, ct); PpaCompiler.Work(selected.Select(b => (b.Instrument, b.Coverage)), detail, i => PpaQuantitiesStore.Clock(data, i.Delivery.Clock.Code));
        if (selected.IsEmpty) throw PpaCompiler.Error("ppa_scope", "The selected revision has no retained binding to value.");
        if (selected.Select(b => b.Instrument.Currency).Distinct().Count() != 1) throw PpaCompiler.Error("ppa_currency", "The bounded preview requires one exact currency.");
        data = await database.ReadObservationWindows(connection, data, [], ct, frame.ObservationIds);
        var readsAt = watch.Elapsed.TotalSeconds;
        var prepared = await new PpaReads().Prepare(connection, data, frame, selected, known, new(knowledge, known), IntervalKnowledgePolicy.ResolvedCutoff, pending, detail, ct); var preparedAt = watch.Elapsed.TotalSeconds;
        ct.ThrowIfCancellationRequested(); var session = prepared.Inputs.Session(prepared.Market); var values = new List<object>(); var totals = new List<ValueMeasureSet>(); object? detailPage = null;
        foreach (var b in selected)
        {
            ct.ThrowIfCancellationRequested(); var value = session.Value(b.Instrument, b.Coverage, prepared.Discounting[b.Instrument.Id], ct); var measures = ValueMeasures.From(value).Scale(b.Mw); totals.Add(measures);
            if (inspection is not null && (inspection.DraftSide is not null || b.BindingId == inspection.BindingId))
            {
                inspectValues?.Invoke(b.BindingId, value, b.Mw);
                var side = inspection.DraftSide is { } draftSlot
                    ? value.Sides.SingleOrDefault(s => ((IntervalSideValuation)s.Value).Receipt.Slot == new SideSlot(PpaCompiler.Role(draftSlot.Role), draftSlot.Ordinal)) ?? throw PpaCompiler.Error("ppa_scope", "The inspected draft Side must belong to the supplied terms.")
                    : value.Sides.Single(s => s.SideId == inspection.SideId);
                var rows = ((IntervalSideValuation)side.Value).Measures.Scale(side.Coefficient, b.Mw).Rows;
                detailPage = new
                {
                    b.BindingId,
                    side.SideId,
                    inspection.DraftSide,
                    month = request.DetailMonths[0],
                    total = rows.Length,
                    inspection.Offset,
                    inspection.Limit,
                    hasMore = (long)inspection.Offset + inspection.Limit < rows.Length,
                    rows = rows.Skip(inspection.Offset).Take(inspection.Limit).Select(InspectionRow).ToArray()
                };
            }
            if (pivot is not null) foreach (var side in value.Sides)
            {
                var leg = (IntervalSideValuation)side.Value; var slot = leg.Receipt.Slot;
                PivotPeriods(pivot, leg.Measures.Scale(side.Coefficient, b.Mw), b.BindingId.ToString(), $"Binding {selected.IndexOf(b) + 1}",
                    $"{b.BindingId}:{side.SideId}", $"{PpaCompiler.Role(slot.Role)} · {slot.Ordinal + 1}", ct);
            }
            values.Add(new
            {
                b.TradeId,
                b.Revision,
                b.BindingId,
                instrumentId = b.Instrument.Id,
                identity = DefinitionIdentity.For(b.Instrument).Digest,
                quantity = b.Mw.ToString(),
                coverage = b.Coverage,
                measures = Measures(measures, false),
                sides = value.Sides.Select(s =>
                {
                    var leg = (IntervalSideValuation)s.Value; var slot = leg.Receipt.Slot;
                    return new { sideId = s.SideId, role = PpaCompiler.Role(slot.Role), slot.Ordinal, coefficient = s.Coefficient.ToString(), measures = Measures(leg.Measures.Scale(s.Coefficient, b.Mw), rows: inspection is null), receipt = ScopeReceipt(leg.Receipt) };
                })
            });
        }
        var valuedAt = watch.Elapsed.TotalSeconds; ct.ThrowIfCancellationRequested();
        await Authority(connection, heads.Select(r => r.Id("reference_catalog_id")).Append(data.ReferenceRevision.CatalogId), ct);
        await MarketBundle.Require(connection, SelectedManifest(frame), ct);
        capture?.Invoke(prepared, selected, [.. totals]);
        var pivotResult = pivot is null ? null : await SchedulePivotLabels.Read(connection, pivot.Finish(), ct);
        var contractQuantities = selected.Select(b => b.Instrument.UnitQuantity.Specification).Distinct().ToArray();
        return new
        {
            currency = selected[0].Instrument.Currency,
            contractQuantitySpecification = contractQuantities.Length == 1 ? contractQuantities[0] : (ReferenceKey?)null,
            contractQuantitySpecifications = contractQuantities,
            scope = new { product = "ppa", request.Scope, request.SelectedIds, request.ExplicitSubset },
            measure = "ValueExcludingOverdue",
            measureLabel = ValueMeasureSet.Label,
            valueExcludingOverdue = Sum(totals.Select(m => m.ValueExcludingOverdue)),
            completePv = totals.Any(m => m.HasOverdue) ? null : Sum(totals.Select(m => m.ValueExcludingOverdue)),
            overdueKnownBalance = Sum(totals.Select(m => m.OverdueKnownBalance)),
            overdueEstimated = Sum(totals.Select(m => m.OverdueEstimated)),
            unavailableReason = totals.Any(m => m.HasOverdue) ? "due_cash_policy_required" : null,
            bindings = values,
            classes = totals.SelectMany(m => m.Classes).GroupBy(p => p.Key).OrderBy(g => g.Key).Select(g => new { kind = g.Key.ToString(), amount = Sum(g.Select(p => p.Value)) }),
            pivot = pivotResult,
            coverages = totals.SelectMany(m => m.Coverages).GroupBy(p => p.Key).OrderBy(g => g.Key).Select(g => new { kind = g.Key.ToString(), amount = Sum(g.Select(p => p.Value)) }),
            detail = detailPage,
            receipt = InputReceipt(prepared, knowledge, request.PendingActuals),
            work = new { session.RowEvaluations, session.GraphEvaluatedNodes, session.GraphReusedReads, session.UniqueSideCalculations, session.UnitValuations, session.ReusedUnitValues, prepared.Inputs.SeriesValidations, prepared.Inputs.SeriesSelections },
            measurement = new { admissionAndDefinitionReadsSeconds = readsAt, readsAndPreparationSeconds = preparedAt - readsAt, valuationAndConstructionSeconds = valuedAt - preparedAt, throughResultConstructionSeconds = watch.Elapsed.TotalSeconds, allocatedBytes = GC.GetTotalAllocatedBytes(false) - allocated, peakWorkingSetBytes = process.PeakWorkingSet64 }
        };
    }
    internal static object InputReceipt(PpaPrepared prepared, Guid knowledge, string pendingActuals)
    {
        var receipt = prepared.Inputs.Receipt;
        return new
        {
            powerLocations = prepared.PowerLocations,
            receipt.Definitions,
            receipt.Reference,
            receipt.Snapshot,
            receipt.ValuationAt,
            receipt.KnownAt,
            receipt.KnowledgeContext,
            tradingKnowledgeContext = knowledge,
            readContexts = prepared.ReadContexts,
            pendingActuals = pendingActuals,
            receipt.Coverage,
            receipt.Implementations,
            quantityRevisions = receipt.QuantityRevisions.Select(q => new { series = q.Series, revision = q.Revision, knownAt = q.KnownAt, context = q.Context }),
            actuals = receipt.Actuals.Select(a => new { batch = a.Batch, revision = a.Revision, knownAt = a.KnownAt }),
            receipt.Shapes,
            receipt.AssetVersions,
            observations = receipt.MarketInputs.Selections.Select(o => new { input = o.Input, observation = o.Observation.Key }),
            schedules = receipt.Instruments.SelectMany(i => i.Sides).Select(m => m.Side).DistinctBy(s => s.Id).Select(s => new { side = s.Id, manifest = s.RetainedSchedule?.Manifest, generator = s.RetainedSchedule?.GeneratorVersion }),
            clockRules = receipt.ReferenceInputs.Clocks.Select(p => new { clock = p.Key, p.Value.Fingerprint, p.Value.Rules })
        };
    }
    private static object PriceUnit(PriceUnit unit) => new { unit.Currency, unit.Quantity, multiplier = unit.Multiplier.ToString() };
    private static object Price(OpenEtrm.MarketData.ExactUnitPrice price) => new { price.Numerator, price.Denominator, unit = PriceUnit(price.Unit) };
    private static object InspectionRow(ScheduleRowValue r) => new
    {
        r.SideId,
        r.Slot,
        kind = r.Kind.ToString(),
        r.Interval,
        quantity = Exact(r.Quantity),
        quantitySpecification = r.Quantity.Specification,
        quantityState = r.QuantityState.ToString(),
        stage = r.Stage?.ToString(),
        amount = Exact(r.Amount),
        currency = r.Amount.Currency,
        presentValue = r.PresentValue is { } pv ? Exact(pv) : null,
        coefficient = r.Coefficient.ToString(),
        r.DateRule,
        r.ValueAt,
        economicClass = r.Class.ToString(),
        lifecycle = r.Lifecycle?.ToString(),
        coverage = r.Coverage.ToString(),
        r.UnavailableReason,
        discount = r.Discount is { } d ? new { factor = d.DiscountFactor.ToString(), d.Source } : null,
        priceComponents = r.PriceComponents.Select(p => new
        {
            quantity = Exact(p.Quantity),
            quantitySpecification = p.Quantity.Specification,
            price = Price(p.Price),
            state = p.State.ToString(),
            p.Curve,
            multiplier = p.Multiplier.ToString(),
            adder = p.Adder is { } a ? new { value = a.Value.ToString(), unit = PriceUnit(a.Unit) } : null,
            resolution = p.Resolution is { } resolution ? new
            {
                state = resolution.State.ToString(),
                price = resolution.Price is { } resolved ? Price(resolved) : null,
                estimate = resolution.Estimate is { } estimate ? Price(estimate) : null,
                resolution.DueAt,
                resolution.Publication,
                resolution.LiveMarketRiskCoverage,
                resolution.ForwardLineage,
                actual = resolution.Actual is { } actual ? new { actual.BatchId, actual.Revision, actual.KnownAt, price = new { value = actual.Price.Value.ToString(), unit = PriceUnit(actual.Price.Unit) } } : null,
                resolution.Anchor,
                resolution.Reason
            } : null
        }),
        quantityLineage = r.QuantityLineage.Select(q => new { quantityScope = "absolute_asset_energy_before_contract_normalization", q.Asset, q.Source, q.AssetVersion, q.Series, q.Revision, q.KnownAt, q.ContextId, q.MeterDueAt, stage = q.Stage.ToString(), sourceStage = q.SourceStage.ToString(), state = q.State.ToString(), energy = Exact(q.Energy), quantitySpecification = q.Energy.Specification }),
        r.CapacityVersions,
        capacityDays = r.CapacityDays.Select(d => new { quantityScope = "per_contract_mw", d.OperatingDay, d.Version, d.Location, perUnit = Exact(d.PerUnit), quantitySpecification = d.PerUnit.Specification })
    };
    private static object Sum(IEnumerable<ExactMoney> values) => Exact(values.Aggregate((a, b) => a.Add(b)));
    private static object ScopeReceipt(IntervalScopeReceipt receipt) => new { receipt.Instrument, receipt.Side, receipt.Slot, receipt.Coverage, receipt.Model, receipt.NumericalPolicy, receipt.ScheduleGraphManifest, receipt.ScheduleScenario, receipt.RetainedScheduleManifest, factors = receipt.Factors.Select(f => new { f.Payment, factor = f.DiscountFactor.ToString(), f.Source }) };
    private static object Measures(ValueMeasureSet m, bool detail = true, bool rows = true) => new
    {
        valueExcludingOverdue = Exact(m.ValueExcludingOverdue),
        completePv = m.CompletePv is { } pv ? Exact(pv) : null,
        m.UnavailableReason,
        m.HasOverdue,
        overdueKnownBalance = Exact(m.OverdueKnownBalance),
        overdueEstimated = Exact(m.OverdueEstimated),
        realisedCash = Exact(m.RealisedCash),
        realisedDeliveryValue = Exact(m.RealisedDeliveryValue),
        estimatedHoldingValue = Exact(m.EstimatedHoldingValue),
        modeledFromFrozenAnchor = Exact(m.ModeledFromFrozenAnchor),
        classes = m.Classes.Select(p => new { kind = p.Key.ToString(), amount = Exact(p.Value) }),
        coverages = m.Coverages.Select(p => new { kind = p.Key.ToString(), amount = Exact(p.Value) }),
        periods = (detail ? m.Periods : []).Select(p => new { p.Key, p.Rows, month = p.Key.Month, kind = p.Key.Kind.ToString(), quantityState = p.Key.QuantityState.ToString(), economicClass = p.Key.Class.ToString(), lifecycle = p.Key.Lifecycle?.ToString(), coverage = p.Key.Coverage.ToString(), p.Key.ValueAt, quantitySpecification = p.Quantity.Specification, quantity = Exact(p.Quantity), amount = Exact(p.Amount), presentValue = p.PresentValue is { } pv ? Exact(pv) : null }),
        rows = (detail && rows ? m.Rows : []).Select(InspectionRow)
    };
}
