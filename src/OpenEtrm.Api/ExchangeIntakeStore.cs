using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Npgsql;
using OpenEtrm.Api.Connectors;
using OpenEtrm.Api.Margin;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExchangeContractMappingSaveRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] Guid SnapshotId,
    [property: JsonRequired] int ExpectedRevision,
    [property: JsonRequired] string ProviderCode,
    [property: JsonRequired] string ExchangeCode,
    [property: JsonRequired] string ProductCode,
    [property: JsonRequired] string ContractCode,
    [property: JsonRequired] string MaturityPeriod,
    [property: JsonRequired] string InstrumentKind,
    string? OptionRight,
    string? StrikePrice,
    [property: JsonRequired] Guid DefinitionRevisionId,
    [property: JsonRequired] Guid SeriesId,
    [property: JsonRequired] string SourceCode);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SyntheticSettlementImportRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] Guid SnapshotId,
    [property: JsonRequired] string Venue,
    [property: JsonRequired] DateOnly BusinessDate,
    [property: JsonRequired] string Role,
    [property: JsonRequired] int RevisionNumber);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PromoteExchangeSettlementRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] Guid SnapshotId,
    [property: JsonRequired] Guid StagedSettlementId,
    [property: JsonRequired] Guid MappingId,
    [property: JsonRequired, JsonConverter(typeof(PublicationInstantConverter))] DateTimeOffset ObservedAtUtc);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SyntheticClearingStatementImportRequest(
    [property: JsonRequired] Guid RequestId,
    [property: JsonRequired] Guid SnapshotId,
    [property: JsonRequired] string Venue,
    [property: JsonRequired] DateOnly BusinessDate,
    [property: JsonRequired] int RevisionNumber,
    [property: JsonRequired] string ClearingFirmCode,
    [property: JsonRequired] string AccountCode);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReconcilePositionInput(
    [property: JsonRequired] string ExchangeCode,
    [property: JsonRequired] string ProductCode,
    [property: JsonRequired] string ContractCode,
    [property: JsonRequired] string MaturityPeriod,
    [property: JsonRequired] string InstrumentKind,
    string? OptionRight,
    string? StrikePrice,
    [property: JsonRequired] string LongLots,
    [property: JsonRequired] string ShortLots,
    [property: JsonRequired] string SettlementPrice,
    [property: JsonRequired] string CurrencyCode,
    string? VariationMarginAmount);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReconcileRequirementInput(
    [property: JsonRequired] string Component,
    [property: JsonRequired] string CurrencyCode,
    [property: JsonRequired] string Amount,
    [property: JsonRequired] string MethodCode,
    string? ProgramCode);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReconcileClearingStatementRequest(
    [property: JsonRequired] Guid SnapshotId,
    [property: JsonRequired] Guid StatementRecordId,
    [property: JsonRequired] string Mode,
    ImmutableArray<ReconcilePositionInput>? BookPositions,
    ImmutableArray<ReconcileRequirementInput>? AssessedRequirements,
    string? AssessedVariationMargin,
    bool UseStatementPositionsForMarginProxy = false);

public sealed record ExchangeTargetSeriesChoice(
    Guid DefinitionRevisionId,
    Guid SeriesId,
    string SeriesCode,
    string? ContractKind,
    string? FuturesSeriesCode,
    string? CurveCode,
    string? CurveName,
    string QuoteCode,
    string CurrencyCode,
    string CurrencyDisplayCode,
    string UnitCode,
    string UnitSymbol,
    string ClearingIncrement,
    string? DeliveryFrom,
    string? DeliveryTo,
    string Label);

public sealed record ExchangeTargetSourceChoice(string Code, string Kind, string Locator);

public sealed record ExchangeIntakeSummary(
    int BatchCount,
    int SettlementCount,
    int PromotedCount,
    int MappingCount,
    int ClearingStatementCount);

public sealed record ExchangeSettlementPromotionView(
    Guid Id,
    Guid MappingId,
    Guid ObservationId,
    Guid DefinitionRevisionId,
    Guid SeriesId,
    string SourceCode,
    string ObservedAtUtc,
    Guid? CorrectsObservationId,
    int PublicationOrder);

public sealed record ExchangeStagedSettlementView(
    Guid Id,
    Guid BatchId,
    string ProvenanceKind,
    string ConnectorId,
    string ProviderCode,
    string ExchangeCode,
    string ProductCode,
    string ContractCode,
    string MaturityPeriod,
    string InstrumentKind,
    string? OptionRight,
    string? StrikePrice,
    string BusinessDate,
    string? ObservedAtUtc,
    string Role,
    string PublicationState,
    int RevisionNumber,
    string Price,
    string? PreviousRevisionPrice,
    string? PriceDelta,
    string CurrencyCode,
    string QuoteUnitCode,
    string? Volume,
    string? OpenInterest,
    string DocumentSha256,
    int PublicationOrder,
    ExchangeSettlementPromotionView? Promotion,
    ImmutableArray<Guid> MatchingMappingIds);

public sealed record ExchangeContractMappingView(
    Guid Id,
    string ProviderCode,
    string ExchangeCode,
    string ProductCode,
    string ContractCode,
    string MaturityPeriod,
    string InstrumentKind,
    string? OptionRight,
    string? StrikePrice,
    int Revision,
    Guid DefinitionRevisionId,
    Guid SeriesId,
    Guid ReferenceCatalogId,
    Guid ReferenceRevisionId,
    string SourceCode,
    int PublicationOrder);

public sealed record ExchangeIntakeBatchView(
    Guid Id,
    string ConnectorId,
    string ProviderCode,
    string ProvenanceKind,
    string IntakeKind,
    Guid RequestId,
    string StartedAtUtc,
    string CompletedAtUtc,
    string InputSha256,
    string OutputSha256,
    JsonElement Documents,
    bool TradingEnabled,
    int RecordCount,
    int PublicationOrder);

public sealed record ExchangeClearingStatementView(
    Guid Id,
    Guid BatchId,
    string ProvenanceKind,
    string ConnectorId,
    string StatementId,
    int RevisionNumber,
    string? PredecessorStatementId,
    string ClearingHouseCode,
    string ClearingFirmCode,
    string AccountCode,
    string AccountClass,
    string BusinessDate,
    string AsOfUtc,
    string SourceVersion,
    string DocumentSha256,
    JsonElement Positions,
    JsonElement Requirements,
    int PublicationOrder);

public sealed record ExchangeIntakeWorkspace(
    Guid CatalogId,
    Guid DefinitionRevisionId,
    bool Working,
    bool CanEdit,
    bool SyntheticImportEnabled,
    string DefaultBusinessDate,
    string DefaultObservedAtUtc,
    ExchangeIntakeSummary Summary,
    ImmutableArray<ExchangeContractMappingView> Mappings,
    ImmutableArray<ExchangeIntakeBatchView> Batches,
    ImmutableArray<ExchangeStagedSettlementView> Settlements,
    ImmutableArray<ExchangeClearingStatementView> ClearingStatements,
    ImmutableArray<ExchangeTargetSeriesChoice> SeriesChoices,
    ImmutableArray<ExchangeTargetSourceChoice> SourceChoices);

public sealed record ExchangeMarginProxySummary(
    string AdapterId,
    string MethodFamily,
    string MethodVersion,
    string ResultKind,
    string CurrencyCode,
    string InitialMargin,
    string MaintenanceMargin,
    string AddOnMargin,
    string TotalRequirement,
    string InputSha256,
    string OutputSha256);

public sealed record ExchangePositionDifferenceView(
    string ContractKey,
    string Status,
    string? StatementLongLots,
    string? StatementShortLots,
    string? BookLongLots,
    string? BookShortLots,
    string? StatementPrice,
    string? BookPrice,
    string? StatementVariationMargin,
    string? BookVariationMargin);

public sealed record ExchangeMarginDifferenceView(
    string Component,
    string CurrencyCode,
    string? StatedAmount,
    string? AssessedAmount,
    string? Variance,
    bool Matched,
    bool CoverageComplete);

public sealed record ExchangeClearingReconciliationResult(
    Guid StatementRecordId,
    string StatementId,
    int RevisionNumber,
    string ClearingHouseCode,
    string ClearingFirmCode,
    string AccountCode,
    string AccountClass,
    string BusinessDate,
    string Mode,
    string ProvenanceKind,
    string PositionBasis,
    string Status,
    ExchangeMarginProxySummary? MarginProxySummary,
    ImmutableArray<ExchangePositionDifferenceView> PositionDifferences,
    ImmutableArray<ExchangeMarginDifferenceView> MarginDifferences);

internal sealed class ExchangeIntakeStore(PreviewDatabase database, bool syntheticImportEnabled)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Regex IntakeCodePattern = new(@"\A[A-Za-z0-9._:-]{1,64}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex SourceCodePattern = new(@"\A[a-z][a-z0-9_.-]{0,63}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static bool IsIntakeCode(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 64 && IntakeCodePattern.IsMatch(value);
    private static bool IsSourceCode(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 64 && SourceCodePattern.IsMatch(value);
    private static bool IsIntakeDate(DateOnly d) => d >= new DateOnly(1970, 1, 1) && d <= new DateOnly(2100, 12, 31);

    internal static string Refusal(string code) => code switch
    {
        "exchange_denied" => "This exchange intake operation requires current authorization and an editable working context.",
        "exchange_request_conflict" => "This request identity was already used for different exchange intake inputs. Retry the unchanged original request or use a new request identity.",
        "exchange_mapping_stale" => "This contract mapping changed since it was loaded. Reload the current revision before saving.",
        "exchange_mapping_input" => "Supply valid exchange contract codes, maturity period, instrument kind and native target identifiers.",
        "exchange_mapping_target" => "Select a sealed, visible native quoted series and reference source in the current market catalog.",
        "exchange_mapping_mismatch" => "The selected mapping does not match the staged settlement's exchange contract key.",
        "exchange_intake_input" => "Supply a valid bounded intake batch with matching request identity and SHA-256 provenance.",
        "exchange_settlement_conflict" => "A different price or fact already exists for this exchange contract, business date, role and revision number.",
        "exchange_settlement_predecessor" => "Import revision N-1 for the same contract, business date and role before importing revision N.",
        "exchange_settlement_missing" => "The selected staged settlement revision is not visible in the current context.",
        "exchange_promote_input" => "Supply exact request, staged settlement, mapping and UTC cut instant values.",
        "exchange_promote_time" => "Supply an explicit non-future UTC instant within 1 day of the business date (matching any provider-supplied timestamp) when promoting a settlement.",
        "exchange_promote_currency" => "The staged settlement currency must match the mapped native series quote currency.",
        "exchange_promote_unit" => "The staged settlement quote unit must match the mapped native series quote unit (with quote multiplier 1).",
        "exchange_promotion_conflict" => "This staged settlement revision was already promoted under different mapping or timestamp terms.",
        "exchange_promotion_predecessor" => "Promote revision N-1 before promoting revision N so the native observation correction chain stays intact.",
        "exchange_promotion_mismatch" => "Promoting a revision correction requires the same native series, source and observed UTC instant as revision N-1.",
        "exchange_statement_conflict" => "A different clearing statement payload already exists for this clearing house, firm, account, statement ID and revision.",
        "exchange_statement_predecessor" => "Import revision N-1 for this clearing statement before importing revision N.",
        _ when code.Contains("clearing increment", StringComparison.OrdinalIgnoreCase) =>
            "The staged settlement price violates the mapped native quote's explicit clearing increment.",
        _ when code.Contains("role/domain", StringComparison.OrdinalIgnoreCase) =>
            "The staged settlement role or price is outside the mapped native quote's explicit bounds.",
        _ => "The exchange intake operation was refused by the market data and authority rules."
    };

    internal async Task<ExchangeIntakeWorkspace> Read(NpgsqlConnection connection, PinnedContext pin, CancellationToken ct)
    {
        var frame = pin.RequireFrame();
        var raw = await ReadRawState(connection, ct);
        var data = await database.Read(connection, ct, observationIds: [], referenceScope: ReferenceReadScope.AllVisible);

        var mappings = raw.Mappings;
        var mappingsByContractKey = mappings
            .GroupBy(ContractKey, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(m => m.Revision).Select(m => m.Id).ToImmutableArray(), StringComparer.Ordinal);

        var revLookup = new Dictionary<string, (string PriceText, SignedRatio Value)>(StringComparer.Ordinal);
        foreach (var s in raw.Settlements)
        {
            if (SignedRatio.TryParse(s.Price, out var parsed))
                revLookup[RevisionLookupKey(s, s.RevisionNumber)] = (s.Price, parsed);
        }

        var settlements = ImmutableArray.CreateBuilder<ExchangeStagedSettlementView>(raw.Settlements.Length);
        foreach (var s in raw.Settlements)
        {
            string? prevPriceText = null;
            string? deltaText = null;
            if (s.RevisionNumber > 1 &&
                revLookup.TryGetValue(RevisionLookupKey(s, s.RevisionNumber - 1), out var prev) &&
                SignedRatio.TryParse(s.Price, out var currentPrice))
            {
                var delta = currentPrice - prev.Value;
                var deltaFormatted = HalfEven18.Report(delta);
                prevPriceText = prev.PriceText;
                deltaText = delta.CompareTo(SignedRatio.Zero) > 0 ? "+" + deltaFormatted : deltaFormatted;
            }
            var matching = mappingsByContractKey.TryGetValue(ContractKey(s), out var matchedIds)
                ? matchedIds
                : ImmutableArray<Guid>.Empty;
            settlements.Add(s with
            {
                PreviousRevisionPrice = prevPriceText,
                PriceDelta = deltaText,
                MatchingMappingIds = matching
            });
        }

        var seriesChoices = BuildSeriesChoices(data);
        var sourceChoices = BuildSourceChoices(data);
        var builtSettlements = settlements.ToImmutable();
        var summary = raw.Counts ?? new ExchangeIntakeSummary(
            raw.Batches.Length,
            builtSettlements.Length,
            builtSettlements.Count(s => s.Promotion is not null),
            mappings.Length,
            raw.ClearingStatements.Length);

        return new(
            database.Manifest.CatalogId,
            data.DefinitionRevision.RevisionId,
            raw.Working,
            raw.CanEdit,
            syntheticImportEnabled,
            frame.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ConnectorValidation.FormatUtc(frame.At),
            summary,
            mappings,
            raw.Batches,
            builtSettlements,
            raw.ClearingStatements,
            seriesChoices,
            sourceChoices);
    }

    internal async Task<JsonElement> SaveMapping(NpgsqlConnection connection, ExchangeContractMappingSaveRequest request, CancellationToken ct)
    {
        if (request is null || request.RequestId == Guid.Empty || request.ExpectedRevision < 0 ||
            request.DefinitionRevisionId == Guid.Empty || request.SeriesId == Guid.Empty ||
            !IsIntakeCode(request.ProviderCode) || !IsIntakeCode(request.ExchangeCode) ||
            !IsIntakeCode(request.ProductCode) || !IsIntakeCode(request.ContractCode) ||
            !ConnectorValidation.IsMaturityPeriod(request.MaturityPeriod) || !IsSourceCode(request.SourceCode))
            throw new MarketDataException("exchange_mapping_input", Refusal("exchange_mapping_input"));

        var kind = ParseEnum<ExecutionInstrumentKind>(request.InstrumentKind, "exchange_mapping_input");
        ExecutionOptionRight? optRight = string.IsNullOrWhiteSpace(request.OptionRight)
            ? null
            : ParseEnum<ExecutionOptionRight>(request.OptionRight, "exchange_mapping_input");
        ExactDecimal? strike = string.IsNullOrWhiteSpace(request.StrikePrice)
            ? null
            : ParseDecimal(request.StrikePrice, "exchange_mapping_input");
        if (kind == ExecutionInstrumentKind.FuturesOption && (optRight is null || strike is null))
            throw new MarketDataException("exchange_mapping_input", "Option contract mappings require an explicit option right and strike price.");
        if (kind != ExecutionInstrumentKind.FuturesOption && (optRight is not null || strike is not null))
            throw new MarketDataException("exchange_mapping_input", "Non-option contract mappings cannot specify an option right or strike price.");

        var body = JsonSerializer.Serialize(new
        {
            expectedRevision = request.ExpectedRevision,
            providerCode = request.ProviderCode,
            exchangeCode = request.ExchangeCode,
            productCode = request.ProductCode,
            contractCode = request.ContractCode,
            maturityPeriod = request.MaturityPeriod,
            instrumentKind = kind.ToString(),
            optionRight = optRight?.ToString(),
            strikePrice = strike?.ToString(),
            definitionRevisionId = request.DefinitionRevisionId,
            seriesId = request.SeriesId,
            sourceCode = request.SourceCode
        }, Json);

        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.save_exchange_contract_mapping($1,$2,$3::jsonb)::text",
            database.Manifest.CatalogId, request.RequestId, body);
        using var doc = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return doc.RootElement.Clone();
    }

    internal async Task<JsonElement> ImportSyntheticSettlements(NpgsqlConnection connection, SyntheticSettlementImportRequest request, CancellationToken ct)
    {
        RequireSyntheticMode();
        if (request is null || request.RequestId == Guid.Empty || request.RevisionNumber is < 1 or > 2 ||
            !IsIntakeDate(request.BusinessDate))
            throw new MarketDataException("exchange_intake_input", "Supply a valid request ID, venue (CME or ICE), business date (1970-01-01 to 2100-12-31), role and revision 1 or 2.");

        var role = ParseEnum<ObservationRole>(request.Role, "exchange_intake_input");
        if (role is not (ObservationRole.DailySettlement or ObservationRole.FinalContractSettlement or ObservationRole.IndexFixing))
            throw new MarketDataException("exchange_intake_input", "Exchange settlement intake supports DailySettlement, FinalContractSettlement or IndexFixing.");

        SettlementPriceBatch batch;
        if (string.Equals(request.Venue, "CME", StringComparison.Ordinal))
        {
            var settings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/cme-settle", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
            using var http = new HttpClient(new SyntheticCmeSettlementProxyHandler(request.RevisionNumber));
            var adapter = new CmeSettlementPriceAdapter(http, settings);
            batch = await ExchangeConnectors.FetchSettlementsAsync(
                adapter, new(request.RequestId, "NYMEX", request.BusinessDate, role, ["SYN_NG", "SYN_CL"], 100), ct);
        }
        else if (string.Equals(request.Venue, "ICE", StringComparison.Ordinal))
        {
            var settings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/ice-settle", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
            using var http = new HttpClient(new SyntheticIceSettlementProxyHandler(request.RevisionNumber));
            var adapter = new IceSettlementPriceAdapter(http, settings);
            batch = await ExchangeConnectors.FetchSettlementsAsync(
                adapter, new(request.RequestId, "IFED", request.BusinessDate, role, ["SYN_H"], 100), ct);
        }
        else
        {
            throw new MarketDataException("exchange_intake_input", "Synthetic settlement intake supports venue CME or ICE.");
        }

        var body = JsonSerializer.Serialize(new
        {
            receipt = SerializeReceipt(batch.Receipt),
            prices = batch.Prices.Select(p => new
            {
                providerCode = p.ProviderCode,
                exchangeCode = p.ExchangeCode,
                productCode = p.ProductCode,
                contractCode = p.ContractCode,
                maturityPeriod = p.MaturityPeriod,
                instrumentKind = p.InstrumentKind.ToString(),
                optionRight = p.OptionRight?.ToString(),
                strikePrice = p.StrikePrice?.ToString(),
                businessDate = p.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                observedAtUtc = p.ObservedAtUtc is { } obs ? ConnectorValidation.FormatUtc(obs) : null,
                role = MapRoleToDb(p.Role),
                publicationState = MapPublicationStateToDb(p.PublicationState),
                revisionNumber = p.RevisionNumber,
                price = p.Price.ToString(),
                currencyCode = p.CurrencyCode,
                quoteUnitCode = p.QuoteUnitCode,
                volume = p.Volume?.ToString(),
                openInterest = p.OpenInterest?.ToString(),
                documentSha256 = p.DocumentSha256
            })
        }, Json);

        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.record_exchange_settlement_batch($1,$2,$3::jsonb)::text",
            database.Manifest.CatalogId, request.RequestId, body);
        using var doc = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return doc.RootElement.Clone();
    }

    internal async Task<JsonElement> PromoteSettlement(NpgsqlConnection connection, PromoteExchangeSettlementRequest request, CancellationToken ct)
    {
        if (request is null || request.RequestId == Guid.Empty || request.StagedSettlementId == Guid.Empty || request.MappingId == Guid.Empty)
            throw new MarketDataException("exchange_promote_input", Refusal("exchange_promote_input"));
        if (!ConnectorValidation.IsStrictUtc(request.ObservedAtUtc))
            throw new MarketDataException("exchange_promote_time", Refusal("exchange_promote_time"));

        var body = JsonSerializer.Serialize(new
        {
            stagedSettlementId = request.StagedSettlementId,
            mappingId = request.MappingId,
            observedAtUtc = ConnectorValidation.FormatUtc(request.ObservedAtUtc)
        }, Json);

        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.promote_exchange_settlement($1,$2,$3::jsonb)::text",
            database.Manifest.CatalogId, request.RequestId, body);
        using var doc = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return doc.RootElement.Clone();
    }

    internal async Task<JsonElement> ImportSyntheticClearingStatement(NpgsqlConnection connection, SyntheticClearingStatementImportRequest request, CancellationToken ct)
    {
        RequireSyntheticMode();
        if (request is null || request.RequestId == Guid.Empty || request.RevisionNumber is < 1 or > 2 ||
            !IsIntakeDate(request.BusinessDate) ||
            !IsIntakeCode(request.ClearingFirmCode) || !IsIntakeCode(request.AccountCode))
            throw new MarketDataException("exchange_intake_input", "Supply a valid request ID, venue (CME or ICE), business date (1970-01-01 to 2100-12-31), revision (1 or 2), clearing firm and account code.");

        ClearingStatementBatch batch;
        if (string.Equals(request.Venue, "CME", StringComparison.Ordinal))
        {
            var settings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/cme-clear", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
            using var http = new HttpClient(new SyntheticCmeClearingStatementProxyHandler(request.RevisionNumber));
            var adapter = new CmeClearingStatementAdapter(http, settings);
            batch = await ExchangeConnectors.FetchStatementsAsync(
                adapter, new(request.RequestId, "CME_CLEARING", request.ClearingFirmCode, request.AccountCode, request.BusinessDate, 10), ct);
        }
        else if (string.Equals(request.Venue, "ICE", StringComparison.Ordinal))
        {
            var settings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/ice-clear", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
            using var http = new HttpClient(new SyntheticIceClearingStatementProxyHandler(request.RevisionNumber));
            var adapter = new IceClearingStatementAdapter(http, settings);
            batch = await ExchangeConnectors.FetchStatementsAsync(
                adapter, new(request.RequestId, "ICE_CLEAR_US", request.ClearingFirmCode, request.AccountCode, request.BusinessDate, 10), ct);
        }
        else
        {
            throw new MarketDataException("exchange_intake_input", "Synthetic clearing statement intake supports venue CME or ICE.");
        }

        var body = JsonSerializer.Serialize(new
        {
            receipt = SerializeReceipt(batch.Receipt),
            statements = batch.Statements.Select(s => new
            {
                statementId = s.StatementId,
                revisionNumber = s.RevisionNumber,
                predecessorStatementId = s.PredecessorStatementId,
                clearingHouseCode = s.ClearingHouseCode,
                clearingFirmCode = s.ClearingFirmCode,
                accountCode = s.AccountCode,
                accountClass = s.AccountClass.ToString(),
                businessDate = s.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                asOfUtc = ConnectorValidation.FormatUtc(s.AsOfUtc),
                sourceVersion = s.SourceVersion,
                documentSha256 = s.DocumentSha256,
                positions = s.Positions.Select(p => new
                {
                    exchangeCode = p.ExchangeCode,
                    productCode = p.ProductCode,
                    contractCode = p.ContractCode,
                    maturityPeriod = p.MaturityPeriod,
                    instrumentKind = p.InstrumentKind.ToString(),
                    optionRight = p.OptionRight?.ToString(),
                    strikePrice = p.StrikePrice?.ToString(),
                    longLots = p.LongLots.ToString(),
                    shortLots = p.ShortLots.ToString(),
                    settlementPrice = p.SettlementPrice.ToString(),
                    currencyCode = p.CurrencyCode,
                    variationMarginAmount = p.VariationMarginAmount?.ToString()
                }),
                requirements = s.Requirements.Select(r => new
                {
                    component = r.Component.ToString(),
                    currencyCode = r.CurrencyCode,
                    amount = r.Amount.ToString(),
                    methodCode = r.MethodCode,
                    programCode = r.ProgramCode
                })
            })
        }, Json);

        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.record_exchange_clearing_statement_batch($1,$2,$3::jsonb)::text",
            database.Manifest.CatalogId, request.RequestId, body);
        using var doc = JsonDocument.Parse((string)(await command.ExecuteScalarAsync(ct))!);
        return doc.RootElement.Clone();
    }

    internal async Task<ExchangeClearingReconciliationResult> ReconcileClearingStatement(
        NpgsqlConnection connection, PinnedContext pin, ReconcileClearingStatementRequest request, CancellationToken ct)
    {
        if (request is null || request.StatementRecordId == Guid.Empty ||
            request.Mode is not ("ExplicitInputs" or "SyntheticMarginProxy"))
            throw new MarketDataException("exchange_reconcile_input", "Select a visible clearing statement and explicit mode (ExplicitInputs or SyntheticMarginProxy).");

        if (request.BookPositions is { Length: > 500 })
            throw new MarketDataException("exchange_reconcile_input", "Reconciliation supports at most 500 book positions.");
        if (request.AssessedRequirements is { Length: > 64 })
            throw new MarketDataException("exchange_reconcile_input", "Reconciliation supports at most 64 assessed requirement lines.");

        if (request.Mode == "ExplicitInputs")
        {
            if (request.AssessedVariationMargin is not null || request.UseStatementPositionsForMarginProxy)
                throw new MarketDataException("exchange_reconcile_input", "ExplicitInputs mode does not accept synthetic-margin-proxy options; include variation margin inside assessedRequirements.");
            if (request.BookPositions is null || request.AssessedRequirements is null)
                throw new MarketDataException("exchange_reconcile_input", "ExplicitInputs reconciliation requires explicit bookPositions and assessedRequirements arrays.");
        }
        else
        {
            RequireSyntheticMode();
            if (request.AssessedRequirements is not null)
                throw new MarketDataException("exchange_reconcile_input", "SyntheticMarginProxy mode computes requirements via the synthetic margin proxy and does not accept assessedRequirements.");
            if (request.BookPositions is not null && request.UseStatementPositionsForMarginProxy)
                throw new MarketDataException("exchange_reconcile_input", "Specify either explicit bookPositions or useStatementPositionsForMarginProxy=true, not both.");
            if (request.BookPositions is null && !request.UseStatementPositionsForMarginProxy)
                throw new MarketDataException("exchange_reconcile_input", "Supply explicit bookPositions, or set useStatementPositionsForMarginProxy=true to run the synthetic margin proxy on statement-reported positions alone.");
        }

        var frame = pin.RequireFrame();
        var row = await ReadClearingStatement(connection, request.StatementRecordId, ct)
            ?? throw new MarketDataException("exchange_statement_missing", "The selected clearing statement is not visible in this context.");

        var statement = ReconstructStatement(row);
        ImmutableArray<ClearingStatementPosition> bookPositions;
        ImmutableArray<ClearingMarginRequirementLine> assessedRequirements;
        ExchangeMarginProxySummary? marginSummary = null;
        string provenanceKind;
        string positionBasis;

        if (request.Mode == "ExplicitInputs")
        {
            bookPositions = ParsePositions(request.BookPositions!.Value);
            assessedRequirements = ParseRequirements(request.AssessedRequirements!.Value);
            provenanceKind = "OperatorSuppliedInputs";
            positionBasis = "OperatorSuppliedBookPositions";
        }
        else
        {
            if (request.BookPositions is { } supplied)
            {
                bookPositions = ParsePositions(supplied);
                positionBasis = "OperatorSuppliedBookPositions";
            }
            else
            {
                bookPositions = statement.Positions;
                positionBasis = "StatementReportedPositionsOnly";
            }

            if (bookPositions.Any(p => !string.Equals(p.CurrencyCode, "USD", StringComparison.Ordinal)) ||
                statement.Positions.Any(p => !string.Equals(p.CurrencyCode, "USD", StringComparison.Ordinal)) ||
                statement.Requirements.Any(r => !string.Equals(r.CurrencyCode, "USD", StringComparison.Ordinal)))
                throw new MarketDataException("exchange_reconcile_input", "SyntheticMarginProxy mode supports only USD positions and margin requirements; supply ExplicitInputs for non-USD statements.");

            var refRevision = new ReferenceRevision(database.Manifest.ReferenceCatalogId, database.Manifest.ReferenceRevisionId);
            var legalEntity = new ReferenceKey(refRevision, "synthetic_entity");
            var calcCurrency = new ReferenceKey(refRevision, "usd");
            var valuationAt = ConnectorValidation.TruncateToMicroseconds(frame.At);
            var cutoffAt = pin.Context is { KnownAt: { } knownText }
                ? ConnectorValidation.TruncateToMicroseconds(SchedulePreview.ParseAt(knownText))
                : ConnectorValidation.UtcNowMicros();
            var marginPositions = bookPositions.Select((p, idx) => new MarginPositionItem(
                DeterministicGuid(statement.StatementId, p.ContractKey, idx),
                DeterministicGuid("trade", p.ContractKey, idx),
                DeterministicGuid("binding", p.ContractKey, idx),
                p.ExchangeCode, p.ProductCode, p.ContractCode, p.MaturityPeriod,
                p.InstrumentKind, p.OptionRight, p.StrikePrice,
                p.ProductCode, p.NetLots, p.LongLots, p.ShortLots,
                underlyingPrice: p.SettlementPrice)).ToImmutableArray();

            var calcRequestId = DeterministicGuid("margin-reconcile",
                $"{row.Id}|{statement.ClearingHouseCode}|{positionBasis}|{ConnectorValidation.FormatUtc(valuationAt)}|{ConnectorValidation.FormatUtc(cutoffAt)}|{request.AssessedVariationMargin ?? ""}",
                bookPositions.Length);
            var rounding = new CashRoundingConvention(calcCurrency, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
            MarginAssessmentReceipt marginReceipt;
            var reqBuilder = ImmutableArray.CreateBuilder<ClearingMarginRequirementLine>();

            if (statement.ClearingHouseCode == "CME_CLEARING")
            {
                var scope = new MarginAccountScope(legalEntity, statement.ClearingHouseCode, statement.ClearingFirmCode,
                    null, statement.AccountCode, statement.AccountClass, "ENERGY_SPAN2", "span2_v1",
                    MarginDirection.ClearedAccountRequirement, grossPositionMargined: false);
                var calcReq = new MarginCalculationRequest(calcRequestId, scope, MarginMethodFamily.CmeSpan2,
                    CmeSpan2MarginAdapter.MethodVersion, "cme_span2_synth_v1", MarginPurpose.ActualPortfolio,
                    statement.BusinessDate, valuationAt, cutoffAt, calcCurrency,
                    rounding, allowSyntheticProxy: true,
                    marginPositions, ImmutableArray<MarginSensitivityItem>.Empty);
                var settings = new MarginEngineConnectionSettings("http://127.0.0.1/synthetic/cme-span2", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
                using var http = new HttpClient(new SyntheticCmeSpan2ProxyHandler("USD"));
                marginReceipt = await MarginAssessment.CalculateAsync(new CmeSpan2MarginAdapter(http, settings), calcReq, ct);

                reqBuilder.Add(new(ClearingMarginComponent.InitialMargin, "USD", ExactDecimal.Parse(marginReceipt.InitialMargin.ToExactString()), CmeSpan2MarginAdapter.MethodVersion, "ENERGY_SPAN2"));
                if (marginReceipt.MaintenanceMargin is { } maint)
                    reqBuilder.Add(new(ClearingMarginComponent.MaintenanceMargin, "USD", ExactDecimal.Parse(maint.ToExactString()), CmeSpan2MarginAdapter.MethodVersion, "ENERGY_SPAN2"));
            }
            else if (statement.ClearingHouseCode == "ICE_CLEAR_US")
            {
                var scope = new MarginAccountScope(legalEntity, statement.ClearingHouseCode, statement.ClearingFirmCode,
                    null, statement.AccountCode, statement.AccountClass, "ICE_ENERGY", "irm2_v1",
                    MarginDirection.ClearedAccountRequirement, grossPositionMargined: false);
                var calcReq = new MarginCalculationRequest(calcRequestId, scope, MarginMethodFamily.IceIrm2,
                    IceIrmMarginAdapter.Irm2MethodVersion, "ice_irm2_synth_v1", MarginPurpose.ActualPortfolio,
                    statement.BusinessDate, valuationAt, cutoffAt, calcCurrency,
                    rounding, allowSyntheticProxy: true,
                    marginPositions, ImmutableArray<MarginSensitivityItem>.Empty);
                var settings = new MarginEngineConnectionSettings("http://127.0.0.1/synthetic/ice-irm", "synthetic-preview", "synthetic-secret", true, 1024 * 1024);
                using var http = new HttpClient(new SyntheticIceIrmProxyHandler("USD"));
                marginReceipt = await MarginAssessment.CalculateAsync(new IceIrmMarginAdapter(http, settings, MarginMethodFamily.IceIrm2), calcReq, ct);

                reqBuilder.Add(new(ClearingMarginComponent.InitialMargin, "USD", ExactDecimal.Parse(marginReceipt.InitialMargin.ToExactString()), IceIrmMarginAdapter.Irm2MethodVersion, "ICE_ENERGY"));
            }
            else
            {
                throw new MarketDataException("exchange_reconcile_input", $"SyntheticMarginProxy mode does not support clearing house '{statement.ClearingHouseCode}'. Supply ExplicitInputs instead.");
            }

            if (!string.IsNullOrWhiteSpace(request.AssessedVariationMargin))
            {
                var vm = ParseDecimal(request.AssessedVariationMargin, "exchange_reconcile_input");
                reqBuilder.Add(new(ClearingMarginComponent.VariationMargin, "USD", vm,
                    statement.ClearingHouseCode == "CME_CLEARING" ? "cme_vm" : "ice_vm",
                    statement.ClearingHouseCode == "CME_CLEARING" ? "ENERGY_SPAN2" : "ICE_ENERGY"));
            }

            assessedRequirements = reqBuilder.ToImmutable();
            provenanceKind = marginReceipt.ResultKind.ToString();
            marginSummary = new(
                marginReceipt.AdapterId,
                marginReceipt.MethodFamily.ToString(),
                marginReceipt.MethodVersion,
                marginReceipt.ResultKind.ToString(),
                marginReceipt.CalculationCurrency.Code.ToUpperInvariant(),
                marginReceipt.InitialMargin.ToExactString(),
                marginReceipt.MaintenanceMargin?.ToExactString() ?? "0",
                marginReceipt.IntermediaryAddOn?.ToExactString() ?? "0",
                marginReceipt.TotalRequirement.ToExactString(),
                marginReceipt.InputSha256,
                marginReceipt.OutputSha256);
        }

        var report = ClearingStatementReconciler.Reconcile(
            statement,
            statement.ClearingHouseCode,
            statement.ClearingFirmCode,
            statement.AccountCode,
            statement.AccountClass,
            statement.BusinessDate,
            bookPositions,
            assessedRequirements);

        return new(
            row.Id,
            report.StatementId,
            report.RevisionNumber,
            report.ClearingHouseCode,
            report.ClearingFirmCode,
            report.AccountCode,
            report.AccountClass.ToString(),
            report.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            request.Mode,
            provenanceKind,
            positionBasis,
            report.Status.ToString(),
            marginSummary,
            [.. report.PositionDifferences.Select(p => new ExchangePositionDifferenceView(
                p.ContractKey,
                p.Status.ToString(),
                p.StatementLongLots?.ToString(),
                p.StatementShortLots?.ToString(),
                p.BookLongLots?.ToString(),
                p.BookShortLots?.ToString(),
                p.StatementPrice?.ToString(),
                p.BookPrice?.ToString(),
                p.StatementVariationMargin?.ToString(),
                p.BookVariationMargin?.ToString()))],
            [.. report.MarginDifferences.Select(m => new ExchangeMarginDifferenceView(
                m.Component.ToString(),
                m.CurrencyCode,
                m.StatedAmount?.ToString(),
                m.AssessedAmount?.ToString(),
                m.Variance?.ToString(),
                m.Matched,
                m.CoverageComplete))]);
    }

    private void RequireSyntheticMode()
    {
        if (!syntheticImportEnabled)
            throw new MarketDataException("exchange_synthetic_forbidden", "Synthetic exchange proxy endpoints are disabled in hosted mode.");
    }

    private async Task<RawExchangeIntakeState> ReadRawState(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.read_exchange_intake($1)::text", database.Manifest.CatalogId);
        var payload = (string)(await command.ExecuteScalarAsync(ct))!;
        return JsonSerializer.Deserialize<RawExchangeIntakeState>(payload, Json)
            ?? throw new MarketDataException("exchange_intake_read", "Unable to read exchange intake state.");
    }

    private async Task<ExchangeClearingStatementView?> ReadClearingStatement(NpgsqlConnection connection, Guid statementRecordId, CancellationToken ct)
    {
        await using var command = ScheduleStore.Command(connection,
            "SELECT market_data.read_exchange_clearing_statement($1,$2)::text", database.Manifest.CatalogId, statementRecordId);
        var scalar = await command.ExecuteScalarAsync(ct);
        if (scalar is null or DBNull) return null;
        return JsonSerializer.Deserialize<ExchangeClearingStatementView>((string)scalar, Json);
    }

    private static ImmutableArray<ExchangeTargetSeriesChoice> BuildSeriesChoices(PreviewData data)
    {
        var contractsById = data.Definitions["contracts"].ToDictionary(c => c.Id("id"));
        var curveByContract = data.Definitions["curve_members"]
            .GroupBy(m => m.Id("contract_id"))
            .ToDictionary(g => g.Key, g => g.OrderBy(m => m.Text("curve_code"), StringComparer.Ordinal).First().Text("curve_code"));
        var curveNameByCode = data.Definitions["curves"].ToDictionary(
            c => c.Text("code"),
            c => c.TryGetProperty("display_name", out var dn) && dn.ValueKind == JsonValueKind.String ? dn.GetString()!
               : c.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString()!
               : c.Text("code"),
            StringComparer.Ordinal);
        var quotesByCode = data.Quotes.ToDictionary(q => q.Key.Code, StringComparer.Ordinal);
        var currencyDisplayByCode = data.References["currencies"].ToDictionary(
            c => c.Text("code"),
            c => c.TryGetProperty("display_code", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString()! : c.Text("code").ToUpperInvariant(),
            StringComparer.Ordinal);
        var qtyUnitByCode = data.References["quantity_specifications"].ToDictionary(
            q => q.Text("code"),
            q => q.Text("unit_code"),
            StringComparer.Ordinal);
        var unitSymbolByCode = data.References["units"].ToDictionary(
            u => u.Text("code"),
            u => u.TryGetProperty("symbol", out var sym) && sym.ValueKind == JsonValueKind.String ? sym.GetString()! : u.Text("code"),
            StringComparer.Ordinal);

        var choices = ImmutableArray.CreateBuilder<ExchangeTargetSeriesChoice>();
        foreach (var s in data.Definitions["series"])
        {
            var quoteCode = s.OptionalText("quote_code");
            if (quoteCode is null || !quotesByCode.TryGetValue(quoteCode, out var quote)) continue;
            var seriesId = s.Id("id");
            var seriesCode = s.Text("code");
            var contractId = s.OptionalId("contract_id");
            string? kind = null, futuresCode = null, delFrom = null, delTo = null, curveCode = null, curveName = null;
            if (contractId is { } cid && contractsById.TryGetValue(cid, out var contract))
            {
                kind = contract.OptionalText("kind");
                futuresCode = contract.OptionalText("futures_series_code");
                delFrom = contract.OptionalText("delivery_from");
                delTo = contract.OptionalText("delivery_to");
                if (curveByContract.TryGetValue(cid, out curveCode))
                    curveNameByCode.TryGetValue(curveCode, out curveName);
            }
            var currDisplay = currencyDisplayByCode.TryGetValue(quote.Currency.Code, out var dc) ? dc : quote.Currency.Code.ToUpperInvariant();
            var unitCode = qtyUnitByCode.TryGetValue(quote.Quantity.Code, out var uc) ? uc : quote.Quantity.Code;
            var unitSymbol = unitSymbolByCode.TryGetValue(unitCode, out var us) ? us : unitCode;
            var inc = quote.ClearingIncrement.ToString();
            var labelHead = curveName ?? curveCode ?? seriesCode;
            var labelMid = futuresCode ?? (delFrom is not null ? delFrom[..Math.Min(7, delFrom.Length)] : seriesCode);
            var label = $"{labelHead} · {labelMid} ({seriesCode} · {currDisplay}/{unitSymbol} · inc {inc})";
            choices.Add(new(
                data.DefinitionRevision.RevisionId, seriesId, seriesCode, kind, futuresCode,
                curveCode, curveName, quoteCode, quote.Currency.Code, currDisplay, unitCode, unitSymbol, inc, delFrom, delTo, label));
        }

        return [.. choices
            .OrderBy(c => c.ContractKind == "future" ? 0 : 1)
            .ThenBy(c => c.CurveCode ?? "", StringComparer.Ordinal)
            .ThenBy(c => c.DeliveryFrom ?? "", StringComparer.Ordinal)
            .ThenBy(c => c.SeriesCode, StringComparer.Ordinal)];
    }

    private static ImmutableArray<ExchangeTargetSourceChoice> BuildSourceChoices(PreviewData data) =>
        [.. data.References["sources"]
            .Select(s => new ExchangeTargetSourceChoice(s.Text("code"), s.Text("kind"), s.Text("locator")))
            .OrderBy(s => s.Code, StringComparer.Ordinal)];

    private static object SerializeReceipt(ConnectorBatchReceipt r) => new
    {
        connectorId = r.ConnectorId,
        providerCode = r.ProviderCode,
        provenanceKind = r.ProvenanceKind.ToString(),
        requestId = r.RequestId,
        startedAtUtc = ConnectorValidation.FormatUtc(r.StartedAtUtc),
        completedAtUtc = ConnectorValidation.FormatUtc(r.CompletedAtUtc),
        inputSha256 = r.InputSha256,
        outputSha256 = r.OutputSha256,
        documents = r.Documents.Select(d => new
        {
            sourceUri = d.SourceUri,
            retrievedAtUtc = ConnectorValidation.FormatUtc(d.RetrievedAtUtc),
            sha256 = d.Sha256,
            mediaType = d.MediaType,
            acquisitionKind = d.AcquisitionKind,
            byteLength = d.ByteLength
        })
    };

    private static string MapRoleToDb(ObservationRole role) => role switch
    {
        ObservationRole.DailySettlement => "daily_settlement",
        ObservationRole.FinalContractSettlement => "final_contract_settlement",
        ObservationRole.IndexFixing => "index_fixing",
        _ => throw new MarketDataException("exchange_intake_input", $"Unsupported settlement role '{role}'.")
    };

    private static string MapPublicationStateToDb(PublicationState state) => state switch
    {
        PublicationState.Preliminary => "preliminary",
        PublicationState.Final => "final",
        _ => throw new MarketDataException("exchange_intake_input", $"Unsupported publication state '{state}'.")
    };

    private static string ContractKey(ExchangeContractMappingView m) =>
        $"{m.ProviderCode}|{m.ExchangeCode}|{m.ProductCode}|{m.ContractCode}|{m.MaturityPeriod}|{m.InstrumentKind}|{m.OptionRight ?? ""}|{m.StrikePrice ?? ""}";

    private static string ContractKey(ExchangeStagedSettlementView s) =>
        $"{s.ProviderCode}|{s.ExchangeCode}|{s.ProductCode}|{s.ContractCode}|{s.MaturityPeriod}|{s.InstrumentKind}|{s.OptionRight ?? ""}|{s.StrikePrice ?? ""}";

    private static string RevisionLookupKey(ExchangeStagedSettlementView s, int rev) =>
        $"{ContractKey(s)}|{s.BusinessDate}|{s.Role}|{rev}";

    private static ExternalClearingStatement ReconstructStatement(ExchangeClearingStatementView row)
    {
        var acctClass = ParseEnum<ClearingAccountClass>(row.AccountClass, "exchange_reconcile_input");
        var bizDate = DateOnly.ParseExact(row.BusinessDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var asOfUtc = ConnectorValidation.ParseStrictUtc(row.AsOfUtc, "exchange_reconcile_input");

        var posBuilder = ImmutableArray.CreateBuilder<ClearingStatementPosition>();
        foreach (var p in row.Positions.EnumerateArray())
        {
            var kind = ParseEnum<ExecutionInstrumentKind>(p.GetProperty("instrumentKind").GetString()!, "exchange_reconcile_input");
            ExecutionOptionRight? optRight = p.TryGetProperty("optionRight", out var orProp) && orProp.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(orProp.GetString())
                ? ParseEnum<ExecutionOptionRight>(orProp.GetString()!, "exchange_reconcile_input")
                : null;
            ExactDecimal? strike = p.TryGetProperty("strikePrice", out var spProp) && spProp.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(spProp.GetString())
                ? ParseDecimal(spProp.GetString()!, "exchange_reconcile_input")
                : null;
            ExactDecimal? vm = p.TryGetProperty("variationMarginAmount", out var vmProp) && vmProp.ValueKind == JsonValueKind.String && !string.IsNullOrEmpty(vmProp.GetString())
                ? ParseDecimal(vmProp.GetString()!, "exchange_reconcile_input")
                : null;
            posBuilder.Add(new(
                p.GetProperty("exchangeCode").GetString()!,
                p.GetProperty("productCode").GetString()!,
                p.GetProperty("contractCode").GetString()!,
                p.GetProperty("maturityPeriod").GetString()!,
                kind, optRight, strike,
                ParseDecimal(p.GetProperty("longLots").GetString()!, "exchange_reconcile_input"),
                ParseDecimal(p.GetProperty("shortLots").GetString()!, "exchange_reconcile_input"),
                ParseDecimal(p.GetProperty("settlementPrice").GetString()!, "exchange_reconcile_input"),
                p.GetProperty("currencyCode").GetString()!,
                vm));
        }

        var reqBuilder = ImmutableArray.CreateBuilder<ClearingMarginRequirementLine>();
        foreach (var r in row.Requirements.EnumerateArray())
        {
            var program = r.TryGetProperty("programCode", out var pcProp) && pcProp.ValueKind == JsonValueKind.String
                ? pcProp.GetString()
                : null;
            reqBuilder.Add(new(
                ParseEnum<ClearingMarginComponent>(r.GetProperty("component").GetString()!, "exchange_reconcile_input"),
                r.GetProperty("currencyCode").GetString()!,
                ParseDecimal(r.GetProperty("amount").GetString()!, "exchange_reconcile_input"),
                r.GetProperty("methodCode").GetString()!,
                program));
        }

        return new(
            row.StatementId, row.RevisionNumber, row.PredecessorStatementId,
            row.ClearingHouseCode, row.ClearingFirmCode, row.AccountCode, acctClass,
            bizDate, asOfUtc, row.SourceVersion, row.DocumentSha256,
            posBuilder.ToImmutable(), reqBuilder.ToImmutable());
    }

    private static ImmutableArray<ClearingStatementPosition> ParsePositions(ImmutableArray<ReconcilePositionInput> inputs)
    {
        var builder = ImmutableArray.CreateBuilder<ClearingStatementPosition>(inputs.Length);
        foreach (var p in inputs)
        {
            if (p is null) throw new MarketDataException("exchange_reconcile_input", "Position entries cannot be null.");
            var kind = ParseEnum<ExecutionInstrumentKind>(p.InstrumentKind, "exchange_reconcile_input");
            ExecutionOptionRight? optRight = string.IsNullOrWhiteSpace(p.OptionRight) ? null : ParseEnum<ExecutionOptionRight>(p.OptionRight, "exchange_reconcile_input");
            ExactDecimal? strike = string.IsNullOrWhiteSpace(p.StrikePrice) ? null : ParseDecimal(p.StrikePrice, "exchange_reconcile_input");
            ExactDecimal? vm = string.IsNullOrWhiteSpace(p.VariationMarginAmount) ? null : ParseDecimal(p.VariationMarginAmount, "exchange_reconcile_input");
            builder.Add(new(p.ExchangeCode, p.ProductCode, p.ContractCode, p.MaturityPeriod, kind, optRight, strike,
                ParseDecimal(p.LongLots, "exchange_reconcile_input"), ParseDecimal(p.ShortLots, "exchange_reconcile_input"),
                ParseDecimal(p.SettlementPrice, "exchange_reconcile_input"), p.CurrencyCode, vm));
        }
        return builder.ToImmutable();
    }

    private static ImmutableArray<ClearingMarginRequirementLine> ParseRequirements(ImmutableArray<ReconcileRequirementInput> inputs)
    {
        var builder = ImmutableArray.CreateBuilder<ClearingMarginRequirementLine>(inputs.Length);
        foreach (var r in inputs)
        {
            if (r is null) throw new MarketDataException("exchange_reconcile_input", "Requirement entries cannot be null.");
            builder.Add(new(
                ParseEnum<ClearingMarginComponent>(r.Component, "exchange_reconcile_input"),
                r.CurrencyCode,
                ParseDecimal(r.Amount, "exchange_reconcile_input"),
                r.MethodCode,
                string.IsNullOrWhiteSpace(r.ProgramCode) ? null : r.ProgramCode));
        }
        return builder.ToImmutable();
    }

    private static TEnum ParseEnum<TEnum>(string text, string code) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new MarketDataException(code, $"Unsupported value '{text}' for {typeof(TEnum).Name}.");

    private static ExactDecimal ParseDecimal(string text, string code)
    {
        try { return ExactDecimal.Parse(text); }
        catch (Exception) { throw new MarketDataException(code, $"Invalid exact decimal '{text}'."); }
    }

    private static Guid DeterministicGuid(string scope, string key, int ordinal)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{scope}|{key}|{ordinal}"));
        Span<byte> bytes = stackalloc byte[16];
        hash.AsSpan(0, 16).CopyTo(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    private sealed record RawExchangeIntakeState(
        bool Working,
        bool CanEdit,
        ExchangeIntakeSummary? Counts,
        ImmutableArray<ExchangeContractMappingView> Mappings,
        ImmutableArray<ExchangeIntakeBatchView> Batches,
        ImmutableArray<ExchangeStagedSettlementView> Settlements,
        ImmutableArray<ExchangeClearingStatementView> ClearingStatements);
}
