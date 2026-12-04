using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Margin;

public enum SpanNovPolicy
{
    ExcludeNov = 1,
    ApplyNovCreditUpToTotalRisk
}

public sealed record SpanCombinedCommodityParameters
{
    public string CombinedCommodityCode { get; }
    public ExactDecimal ShortOptionMinimumPerLot { get; }
    public ExactDecimal SpotMonthChargePerLot { get; }

    public SpanCombinedCommodityParameters(string combinedCommodityCode, ExactDecimal shortOptionMinimumPerLot, ExactDecimal spotMonthChargePerLot)
    {
        if (!ConnectorValidation.IsCode(combinedCommodityCode) ||
            shortOptionMinimumPerLot.CompareTo(default) < 0 || spotMonthChargePerLot.CompareTo(default) < 0)
            throw new MarketDataException("margin_parameter_format", "Combined commodity requires a valid code and nonnegative SOM/spot charges.");
        CombinedCommodityCode = combinedCommodityCode;
        ShortOptionMinimumPerLot = shortOptionMinimumPerLot;
        SpotMonthChargePerLot = spotMonthChargePerLot;
    }
}

public sealed record SpanContractRiskArray
{
    public string CombinedCommodityCode { get; }
    public string ExchangeCode { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public ExecutionInstrumentKind InstrumentKind { get; }
    public ExecutionOptionRight? OptionRight { get; }
    public ExactDecimal? StrikePrice { get; }
    public int TierNumber { get; }
    public bool IsSpotMonth { get; }
    public ExactDecimal CompositeDelta { get; }
    public ImmutableArray<ExactDecimal> ScenarioLosses { get; }

    public SpanContractRiskArray(
        string combinedCommodityCode,
        string exchangeCode,
        string productCode,
        string contractCode,
        string maturityPeriod,
        ExecutionInstrumentKind instrumentKind,
        ExecutionOptionRight? optionRight,
        ExactDecimal? strikePrice,
        int tierNumber,
        bool isSpotMonth,
        ExactDecimal compositeDelta,
        ImmutableArray<ExactDecimal> scenarioLosses)
    {
        if (!ConnectorValidation.IsCode(combinedCommodityCode) || !ConnectorValidation.IsCode(exchangeCode) ||
            !ConnectorValidation.IsCode(productCode) || !ConnectorValidation.IsCode(contractCode) ||
            !ConnectorValidation.IsMaturityPeriod(maturityPeriod) || !Enum.IsDefined(instrumentKind) ||
            tierNumber < 1 || scenarioLosses.IsDefault || scenarioLosses.Length != SpanRiskArrayParser.ScenarioCount)
            throw new MarketDataException("margin_parameter_format", "SPAN contract risk array requires valid codes, positive tier and exactly 16 scenario losses.");
        if (optionRight is not null && !Enum.IsDefined(optionRight.Value))
            throw new MarketDataException("margin_parameter_format", "Invalid option right on SPAN risk array.");
        if (instrumentKind == ExecutionInstrumentKind.FuturesOption && (optionRight is null || strikePrice is null))
            throw new MarketDataException("margin_parameter_format", "Option risk array requires both option right and strike.");
        if (instrumentKind != ExecutionInstrumentKind.FuturesOption && (optionRight is not null || strikePrice is not null))
            throw new MarketDataException("margin_parameter_format", "Non-option risk array cannot carry option right or strike.");
        CombinedCommodityCode = combinedCommodityCode;
        ExchangeCode = exchangeCode;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        InstrumentKind = instrumentKind;
        OptionRight = optionRight;
        StrikePrice = strikePrice;
        TierNumber = tierNumber;
        IsSpotMonth = isSpotMonth;
        CompositeDelta = compositeDelta;
        ScenarioLosses = scenarioLosses;
    }
}

public sealed record SpanIntraCommoditySpreadTier
{
    public string CombinedCommodityCode { get; }
    public int TierA { get; }
    public int TierB { get; }
    public ExactDecimal ChargePerSpread { get; }

    public SpanIntraCommoditySpreadTier(string combinedCommodityCode, int tierA, int tierB, ExactDecimal chargePerSpread)
    {
        if (!ConnectorValidation.IsCode(combinedCommodityCode) || tierA < 1 || tierB < 1 || tierA == tierB ||
            chargePerSpread.CompareTo(default) < 0)
            throw new MarketDataException("margin_parameter_format", "Intra-commodity spread tier requires valid combined commodity, two distinct positive tiers and nonnegative charge.");
        CombinedCommodityCode = combinedCommodityCode;
        TierA = tierA;
        TierB = tierB;
        ChargePerSpread = chargePerSpread;
    }
}

public sealed record SpanInterCommoditySpreadCredit
{
    public string GroupA { get; }
    public string GroupB { get; }
    public ExactDecimal RatioA { get; }
    public ExactDecimal RatioB { get; }
    public ExactDecimal CreditRate { get; }

    public SpanInterCommoditySpreadCredit(string groupA, string groupB, ExactDecimal ratioA, ExactDecimal ratioB, ExactDecimal creditRate)
    {
        if (!ConnectorValidation.IsCode(groupA) || !ConnectorValidation.IsCode(groupB) || groupA == groupB ||
            ratioA.CompareTo(default) <= 0 || ratioB.CompareTo(default) <= 0 ||
            creditRate.CompareTo(default) < 0 || creditRate.CompareTo(ExactDecimal.Parse("1")) > 0)
            throw new MarketDataException("margin_parameter_format", "Inter-commodity spread credit requires two distinct groups, positive ratios and credit rate in [0, 1].");
        GroupA = groupA;
        GroupB = groupB;
        RatioA = ratioA;
        RatioB = ratioB;
        CreditRate = creditRate;
    }
}

public sealed record SpanRiskArrayPackage
{
    public string FormatVersion { get; }
    public string ExchangeGroup { get; }
    public DateOnly EffectiveDate { get; }
    public DateOnly PublicationDate { get; }
    public string ParameterSetVersion { get; }
    public string CurrencyCode { get; }
    public ExactDecimal ExtremeMoveCoverFraction { get; }
    public ExactDecimal MaintenanceToInitialRatio { get; }
    public SpanNovPolicy NovPolicy { get; }
    public ImmutableArray<SpanCombinedCommodityParameters> CombinedCommodities { get; }
    public ImmutableArray<SpanContractRiskArray> Contracts { get; }
    public ImmutableArray<SpanIntraCommoditySpreadTier> IntraSpreadTiers { get; }
    public ImmutableArray<SpanInterCommoditySpreadCredit> InterSpreadCredits { get; }
    public ConnectorEvidenceDocument SourceDocument { get; }

    public SpanRiskArrayPackage(
        string formatVersion,
        string exchangeGroup,
        DateOnly effectiveDate,
        DateOnly publicationDate,
        string parameterSetVersion,
        string currencyCode,
        ExactDecimal extremeMoveCoverFraction,
        ExactDecimal maintenanceToInitialRatio,
        SpanNovPolicy novPolicy,
        ImmutableArray<SpanCombinedCommodityParameters> combinedCommodities,
        ImmutableArray<SpanContractRiskArray> contracts,
        ImmutableArray<SpanIntraCommoditySpreadTier> intraSpreadTiers,
        ImmutableArray<SpanInterCommoditySpreadCredit> interSpreadCredits,
        ConnectorEvidenceDocument sourceDocument)
    {
        if (formatVersion != SpanRiskArrayParser.FormatVersion ||
            !ConnectorValidation.IsCode(exchangeGroup) ||
            !ConnectorValidation.IsSupportedDate(effectiveDate) || !ConnectorValidation.IsSupportedDate(publicationDate) ||
            !ConnectorValidation.IsVersion(parameterSetVersion) || !ConnectorValidation.IsIsoCurrency(currencyCode) ||
            extremeMoveCoverFraction.CompareTo(default) <= 0 || extremeMoveCoverFraction.CompareTo(ExactDecimal.Parse("1")) > 0 ||
            maintenanceToInitialRatio.CompareTo(ExactDecimal.Parse("1")) < 0 ||
            !Enum.IsDefined(novPolicy) ||
            combinedCommodities.IsDefaultOrEmpty || combinedCommodities.Any(c => c is null) ||
            contracts.IsDefaultOrEmpty || contracts.Any(c => c is null) ||
            intraSpreadTiers.IsDefault || intraSpreadTiers.Any(t => t is null) ||
            interSpreadCredits.IsDefault || interSpreadCredits.Any(c => c is null) ||
            sourceDocument is null ||
            DateOnly.FromDateTime(sourceDocument.RetrievedAtUtc.UtcDateTime) < publicationDate)
            throw new MarketDataException("margin_parameter_format", "Supply a complete, valid SPAN risk-array parameter package retrieved on or after its publication date.");

        var ccSet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cc in combinedCommodities)
        {
            if (!ccSet.Add(cc.CombinedCommodityCode))
                throw new MarketDataException("margin_parameter_format", $"Duplicate combined commodity '{cc.CombinedCommodityCode}'.");
        }
        var contractSet = new HashSet<(string, string, string)>();
        foreach (var contract in contracts)
        {
            if (!ccSet.Contains(contract.CombinedCommodityCode))
                throw new MarketDataException("margin_parameter_format", $"Contract references undeclared combined commodity '{contract.CombinedCommodityCode}'.");
            if (!contractSet.Add((contract.ExchangeCode, contract.ProductCode, contract.ContractCode)))
                throw new MarketDataException("margin_parameter_format", $"Duplicate risk-array contract {contract.ExchangeCode}/{contract.ProductCode}/{contract.ContractCode}.");
        }
        var intraSet = new HashSet<(string, int, int)>();
        foreach (var tier in intraSpreadTiers)
        {
            if (!ccSet.Contains(tier.CombinedCommodityCode))
                throw new MarketDataException("margin_parameter_format", $"Intra-spread rule references undeclared combined commodity '{tier.CombinedCommodityCode}'.");
            var pair = tier.TierA < tier.TierB ? (tier.CombinedCommodityCode, tier.TierA, tier.TierB) : (tier.CombinedCommodityCode, tier.TierB, tier.TierA);
            if (!intraSet.Add(pair))
                throw new MarketDataException("margin_parameter_format", $"Duplicate intra-commodity spread tier pair ({tier.CombinedCommodityCode}, {tier.TierA}, {tier.TierB}).");
        }
        var interSet = new HashSet<(string, string)>();
        foreach (var credit in interSpreadCredits)
        {
            if (!ccSet.Contains(credit.GroupA) || !ccSet.Contains(credit.GroupB))
                throw new MarketDataException("margin_parameter_format", "Inter-commodity spread credit references undeclared combined commodity.");
            var pair = string.CompareOrdinal(credit.GroupA, credit.GroupB) < 0 ? (credit.GroupA, credit.GroupB) : (credit.GroupB, credit.GroupA);
            if (!interSet.Add(pair))
                throw new MarketDataException("margin_parameter_format", $"Duplicate inter-commodity spread credit pair ({credit.GroupA}, {credit.GroupB}).");
        }

        FormatVersion = formatVersion;
        ExchangeGroup = exchangeGroup;
        EffectiveDate = effectiveDate;
        PublicationDate = publicationDate;
        ParameterSetVersion = parameterSetVersion;
        CurrencyCode = currencyCode;
        ExtremeMoveCoverFraction = extremeMoveCoverFraction;
        MaintenanceToInitialRatio = maintenanceToInitialRatio;
        NovPolicy = novPolicy;
        CombinedCommodities = combinedCommodities;
        Contracts = contracts;
        IntraSpreadTiers = intraSpreadTiers;
        InterSpreadCredits = interSpreadCredits;
        SourceDocument = sourceDocument;
    }
}

/// <summary>
/// Clean-room parser for synthetic/mapped 16-scenario SPAN-style risk-array packages.
/// Ships no proprietary exchange PA2/PA4/XML tables or copyrighted parameter files.
/// </summary>
public static class SpanRiskArrayParser
{
    public const string FormatVersion = "OPENETRM_SYNTHETIC_SPAN_PA_V1";
    public const int ScenarioCount = 16;

    public static SpanRiskArrayPackage Parse(string text, string sourceUri, DateTimeOffset retrievedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw FormatError("Supply a non-empty risk-array parameter document.");
        var sha256 = ConnectorValidation.Sha256Hex(text);
        var byteLength = System.Text.Encoding.UTF8.GetByteCount(text);
        var doc = new ConnectorEvidenceDocument(sourceUri, retrievedAtUtc, sha256, "text/plain", "operator_parameter_file", byteLength);

        string? exchangeGroup = null, paramVersion = null, currencyCode = null;
        DateOnly effectiveDate = default, publicationDate = default;
        ExactDecimal extremeCover = default, maintToInit = default;
        SpanNovPolicy novPolicy = default;
        var hasHeader = false;

        var ccs = ImmutableArray.CreateBuilder<SpanCombinedCommodityParameters>();
        var ccCodes = new HashSet<string>(StringComparer.Ordinal);
        var contracts = ImmutableArray.CreateBuilder<SpanContractRiskArray>();
        var intraTiers = ImmutableArray.CreateBuilder<SpanIntraCommoditySpreadTier>();
        var interCredits = ImmutableArray.CreateBuilder<SpanInterCommoditySpreadCredit>();

        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var cols = line.Split('|');
            switch (cols[0])
            {
                case "HEADER":
                    if (hasHeader || cols.Length != 10 || cols[1] != FormatVersion)
                        throw FormatError("Expected exactly one valid HEADER record matching OPENETRM_SYNTHETIC_SPAN_PA_V1.");
                    exchangeGroup = RequireCode(cols[2]);
                    effectiveDate = ParseDate(cols[3]);
                    publicationDate = ParseDate(cols[4]);
                    paramVersion = RequireVersion(cols[5]);
                    currencyCode = RequireCurrency(cols[6]);
                    extremeCover = ParseDecimal(cols[7]);
                    maintToInit = ParseDecimal(cols[8]);
                    if (extremeCover.CompareTo(default) <= 0 || extremeCover.CompareTo(ExactDecimal.Parse("1")) > 0 ||
                        maintToInit.CompareTo(ExactDecimal.Parse("1")) < 0)
                        throw FormatError("Extreme-move cover must lie in (0, 1] and maintenance-to-initial ratio must be >= 1.");
                    novPolicy = cols[9] switch
                    {
                        "EXCLUDE_NOV" => SpanNovPolicy.ExcludeNov,
                        "APPLY_NOV_CREDIT" => SpanNovPolicy.ApplyNovCreditUpToTotalRisk,
                        _ => throw FormatError("Unsupported NOV policy.")
                    };
                    hasHeader = true;
                    break;

                case "CC":
                    if (!hasHeader || cols.Length != 4) throw FormatError("Malformed CC record.");
                    var ccCode = RequireCode(cols[1]);
                    var som = ParseDecimal(cols[2]);
                    var spotCharge = ParseDecimal(cols[3]);
                    if (!ccCodes.Add(ccCode)) throw FormatError($"Duplicate combined commodity '{ccCode}'.");
                    ccs.Add(new(ccCode, som, spotCharge));
                    break;

                case "CONTRACT":
                    if (!hasHeader || cols.Length != 13) throw FormatError("Malformed CONTRACT record.");
                    var cc = RequireCode(cols[1]);
                    if (!ccCodes.Contains(cc)) throw FormatError($"Contract references undeclared combined commodity {cc}.");
                    var exch = RequireCode(cols[2]);
                    var prod = RequireCode(cols[3]);
                    var contractCode = RequireCode(cols[4]);
                    var maturity = cols[5];
                    if (!ConnectorValidation.IsMaturityPeriod(maturity)) throw FormatError("Invalid maturity period.");
                    var kind = cols[6] switch
                    {
                        "FUT" => ExecutionInstrumentKind.Future,
                        "OPT" => ExecutionInstrumentKind.FuturesOption,
                        "SWAP" => ExecutionInstrumentKind.ClearedSwap,
                        _ => throw FormatError("Unsupported contract kind.")
                    };
                    ExecutionOptionRight? right = cols[7] switch
                    {
                        "" => null,
                        "C" => ExecutionOptionRight.Call,
                        "P" => ExecutionOptionRight.Put,
                        _ => throw FormatError("Invalid option right.")
                    };
                    ExactDecimal? strike = string.IsNullOrEmpty(cols[8]) ? null : ParseDecimal(cols[8]);
                    if (kind == ExecutionInstrumentKind.FuturesOption && (right is null || strike is null))
                        throw FormatError("Option contracts require both right and strike.");
                    if (kind != ExecutionInstrumentKind.FuturesOption && (right is not null || strike is not null))
                        throw FormatError("Non-option contracts forbid option right and strike.");
                    if (!int.TryParse(cols[9], NumberStyles.None, CultureInfo.InvariantCulture, out var tier) || tier < 1)
                        throw FormatError("Tier number must be a positive integer.");
                    var isSpot = cols[10] switch
                    {
                        "Y" => true,
                        "N" => false,
                        _ => throw FormatError("Spot flag must be Y or N.")
                    };
                    var delta = ParseDecimal(cols[11]);
                    var scenarioStrings = cols[12].Split(',');
                    if (scenarioStrings.Length != ScenarioCount)
                        throw FormatError($"Each SPAN risk array requires exactly {ScenarioCount} scenario values.");
                    var scenarios = scenarioStrings.Select(ParseDecimal).ToImmutableArray();
                    contracts.Add(new(cc, exch, prod, contractCode, maturity, kind, right, strike, tier, isSpot, delta, scenarios));
                    break;

                case "INTRA_SPREAD":
                    if (!hasHeader || cols.Length != 5) throw FormatError("Malformed INTRA_SPREAD record.");
                    var intraCc = RequireCode(cols[1]);
                    if (!int.TryParse(cols[2], NumberStyles.None, CultureInfo.InvariantCulture, out var tierA) || tierA < 1 ||
                        !int.TryParse(cols[3], NumberStyles.None, CultureInfo.InvariantCulture, out var tierB) || tierB < 1)
                        throw FormatError("Intra-commodity spread requires two distinct positive tiers.");
                    var spreadCharge = ParseDecimal(cols[4]);
                    intraTiers.Add(new(intraCc, tierA, tierB, spreadCharge));
                    break;

                case "INTER_CREDIT":
                    if (!hasHeader || cols.Length != 6) throw FormatError("Malformed INTER_CREDIT record.");
                    var groupA = RequireCode(cols[1]);
                    var groupB = RequireCode(cols[2]);
                    var ratioA = ParseDecimal(cols[3]);
                    var ratioB = ParseDecimal(cols[4]);
                    var creditRate = ParseDecimal(cols[5]);
                    interCredits.Add(new(groupA, groupB, ratioA, ratioB, creditRate));
                    break;

                default:
                    throw FormatError($"Unrecognized risk-array record kind '{cols[0]}'.");
            }
        }

        if (!hasHeader || ccs.Count == 0 || contracts.Count == 0)
            throw FormatError("Risk-array package requires a header, combined commodities and contracts.");

        return new(FormatVersion, exchangeGroup!, effectiveDate, publicationDate, paramVersion!, currencyCode!,
            extremeCover, maintToInit, novPolicy, ccs.ToImmutable(), contracts.ToImmutable(),
            intraTiers.ToImmutable(), interCredits.ToImmutable(), doc);
    }

    private static string RequireCode(string text) => ConnectorValidation.IsCode(text) ? text : throw FormatError($"Invalid code '{text}'.");
    private static string RequireVersion(string text) => ConnectorValidation.IsVersion(text) ? text : throw FormatError($"Invalid version '{text}'.");
    private static string RequireCurrency(string text) => ConnectorValidation.IsIsoCurrency(text) ? text : throw FormatError($"Invalid ISO currency '{text}'.");
    private static DateOnly ParseDate(string text) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) && ConnectorValidation.IsSupportedDate(date)
            ? date
            : throw FormatError($"Invalid ISO date '{text}'.");
    private static ExactDecimal ParseDecimal(string text)
    {
        try { return ExactDecimal.Parse(text.Trim()); }
        catch (MarketDataException) { throw FormatError($"Invalid decimal '{text}'."); }
    }
    private static MarketDataException FormatError(string message) => new("margin_parameter_format", message);
}

/// <summary>
/// Clean-room 16-scenario SPAN-style risk-array evaluator using exact rational arithmetic (SignedRatio / ExactMoney).
/// Emits only SyntheticProxy or InternalEstimate results; never presents results as official clearing margin.
/// </summary>
public sealed class SpanRiskArrayEvaluator : IMarginMethodologyAdapter
{
    public const string MethodVersion = "clean_room_span_risk_array_v1";
    public const string SoftwareVersion = "openetrm_span_clean_room_1.0";

    private readonly SpanRiskArrayPackage package;
    private readonly MarginResultKind resultKind;
    private readonly Dictionary<string, SpanCombinedCommodityParameters> ccByCode;
    private readonly Dictionary<(string Exchange, string Product, string Contract), SpanContractRiskArray> contractsByKey;
    private readonly SignedRatio extremeCoverRatio;

    public MarginAdapterDescriptor Descriptor { get; }

    public SpanRiskArrayEvaluator(SpanRiskArrayPackage package, MarginResultKind resultKind, string adapterId = "span_clean_room_local")
    {
        if (package is null) throw new MarketDataException("margin_parameter_missing", "Supply an explicit parsed risk-array package.");
        if (resultKind is not (MarginResultKind.SyntheticProxy or MarginResultKind.InternalEstimate))
            throw new MarketDataException("margin_policy_unsupported",
                "Clean-room local SPAN evaluator may only emit SyntheticProxy or InternalEstimate provenance; official reproduction requires separate conformance.");
        this.package = package;
        this.resultKind = resultKind;
        ccByCode = package.CombinedCommodities.ToDictionary(c => c.CombinedCommodityCode, StringComparer.Ordinal);
        contractsByKey = package.Contracts.ToDictionary(c => (c.ExchangeCode, c.ProductCode, c.ContractCode));
        extremeCoverRatio = ToRatio(package.ExtremeMoveCoverFraction);
        Descriptor = new(
            adapterId,
            MarginMethodFamily.CmeSpanLegacy,
            MethodVersion,
            [resultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: false,
            "Clean-room 16-scenario risk-array evaluator for synthetic/mapped packages; not affiliated with or certified by CME Group.");
    }

    public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.CmeSpanLegacy || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method family/version does not match the clean-room SPAN risk-array evaluator.");
        if (resultKind == MarginResultKind.SyntheticProxy && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy margin evaluation.");
        if (request.Scope.Direction != MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "SPAN risk-array evaluation requires ClearedAccountRequirement scope.");
        if (!string.Equals(request.CalculationCurrency.Code, package.CurrencyCode, StringComparison.OrdinalIgnoreCase))
            throw new MarketDataException("margin_currency_mismatch",
                $"Calculation currency {request.CalculationCurrency.Code} does not match parameter package currency {package.CurrencyCode}.");
        if (request.ParameterSetVersion != package.ParameterSetVersion)
            throw new MarketDataException("margin_parameter_missing",
                $"Requested parameter set {request.ParameterSetVersion} does not match loaded package {package.ParameterSetVersion}.");
        if (request.EffectiveDate != package.EffectiveDate)
            throw new MarketDataException("margin_parameter_missing",
                $"Requested effective date {request.EffectiveDate:yyyy-MM-dd} does not match parameter package effective date {package.EffectiveDate:yyyy-MM-dd}.");
        var cutoffDate = DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime);
        if (package.PublicationDate > cutoffDate || package.SourceDocument.RetrievedAtUtc > request.KnowledgeCutoffUtc)
            throw new MarketDataException("margin_knowledge_cutoff",
                "SPAN parameter package was published or retrieved after the requested knowledge cutoff.");

        var currency = request.CalculationCurrency;
        var zero = ExactMoney.Parse("0", currency);

        // Map every position explicitly; refuse any unmapped contract or missing NOV price.
        var mapped = new List<(MarginPositionItem Position, SpanContractRiskArray Array)>(request.Positions.Length);
        foreach (var pos in request.Positions)
        {
            if (!contractsByKey.TryGetValue((pos.ExchangeCode, pos.ProductCode, pos.ContractCode), out var arr))
                throw new MarketDataException("margin_position_unmapped",
                    $"Position contract {pos.ExchangeCode}/{pos.ProductCode}/{pos.ContractCode} has no entry in parameter set {package.ParameterSetVersion}.");
            if (arr.InstrumentKind != pos.InstrumentKind ||
                arr.MaturityPeriod != pos.MaturityPeriod ||
                arr.OptionRight != pos.OptionRight ||
                arr.StrikePrice != pos.StrikePrice)
                throw new MarketDataException("margin_position_unmapped",
                    $"Position contract {pos.ContractCode} terms or maturity period disagree with risk-array definition.");
            if (package.NovPolicy == SpanNovPolicy.ApplyNovCreditUpToTotalRisk &&
                pos.InstrumentKind == ExecutionInstrumentKind.FuturesOption && pos.OptionSettlementPrice is null)
                throw new MarketDataException("margin_parameter_missing",
                    $"Option position {pos.ContractCode} requires explicit OptionSettlementPrice under APPLY_NOV_CREDIT policy.");
            mapped.Add((pos, arr));
        }

        // Step 1: Per combined commodity scanning risk, standalone scan, intra-spread, delivery charge, SOM & gross per-leg NOV.
        var byCc = mapped.GroupBy(m => m.Array.CombinedCommodityCode, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToArray();

        var ccStates = new Dictionary<string, CcState>(StringComparer.Ordinal);
        foreach (var group in byCc)
        {
            var ccParams = ccByCode[group.Key];
            var items = group.ToArray();

            ExactMoney standaloneSum = zero;
            ExactMoney scanningRisk = zero;
            string bindingScenario;
            var netDelta = SignedRatio.Zero;
            ExactMoney deliveryCharge = zero;
            ExactMoney intraSpreadCharge = zero;
            ExactMoney somFloor = zero;
            ExactMoney? grossDirectMaint = null;

            if (request.Scope.GrossPositionMargined)
            {
                // Gross account: long and short legs never offset each other (neither scan nor NOV).
                var grossTotal = zero;
                foreach (var (pos, arr) in items)
                {
                    if (pos.LongLots.CompareTo(default) > 0)
                    {
                        var (longScan, _) = ScanSingleLeg(ToRatio(pos.LongLots), arr, currency);
                        scanningRisk = scanningRisk.Add(longScan);
                        standaloneSum = standaloneSum.Add(longScan);
                        var legDelivery = arr.IsSpotMonth ? MoneyProduct(pos.LongLots, ccParams.SpotMonthChargePerLot, currency) : zero;
                        deliveryCharge = deliveryCharge.Add(legDelivery);
                        var legRisk = longScan.Add(legDelivery);
                        if (package.NovPolicy == SpanNovPolicy.ApplyNovCreditUpToTotalRisk && pos.InstrumentKind == ExecutionInstrumentKind.FuturesOption)
                        {
                            var longNov = MoneyProduct(pos.LongLots, pos.OptionSettlementPrice!.Value, currency);
                            legRisk = legRisk.Subtract(longNov);
                            if (legRisk.CompareTo(zero) < 0) legRisk = zero;
                        }
                        grossTotal = grossTotal.Add(legRisk);
                    }
                    if (pos.ShortLots.CompareTo(default) > 0)
                    {
                        var (shortScan, _) = ScanSingleLeg(Negate(ToRatio(pos.ShortLots)), arr, currency);
                        scanningRisk = scanningRisk.Add(shortScan);
                        standaloneSum = standaloneSum.Add(shortScan);
                        var legDelivery = arr.IsSpotMonth ? MoneyProduct(pos.ShortLots, ccParams.SpotMonthChargePerLot, currency) : zero;
                        deliveryCharge = deliveryCharge.Add(legDelivery);
                        var legSom = pos.InstrumentKind == ExecutionInstrumentKind.FuturesOption
                            ? MoneyProduct(pos.ShortLots, ccParams.ShortOptionMinimumPerLot, currency)
                            : zero;
                        somFloor = somFloor.Add(legSom);
                        var preSom = shortScan.Add(legDelivery);
                        var legRisk = preSom.CompareTo(legSom) >= 0 ? preSom : legSom;
                        if (package.NovPolicy == SpanNovPolicy.ApplyNovCreditUpToTotalRisk && pos.InstrumentKind == ExecutionInstrumentKind.FuturesOption)
                        {
                            var shortLiability = MoneyProduct(pos.ShortLots, pos.OptionSettlementPrice!.Value, currency);
                            legRisk = legRisk.Add(shortLiability);
                        }
                        grossTotal = grossTotal.Add(legRisk);
                    }
                }
                bindingScenario = "gross_unoffset";
                grossDirectMaint = grossTotal;
            }
            else
            {
                var scenarioTotals = new ExactMoney[SpanRiskArrayParser.ScenarioCount];
                for (var s = 0; s < SpanRiskArrayParser.ScenarioCount; s++) scenarioTotals[s] = zero;

                var tierDeltas = new Dictionary<int, SignedRatio>();
                var spotNetByContract = new Dictionary<(string Exchange, string Product, string Contract), ExactDecimal>();
                var optionNetByContract = new Dictionary<(string Exchange, string Product, string Contract), ExactDecimal>();

                foreach (var (pos, arr) in items)
                {
                    var netLotsRat = ToRatio(pos.NetLots);
                    var (posStandalone, _) = ScanSingleLeg(netLotsRat, arr, currency);
                    standaloneSum = standaloneSum.Add(posStandalone);

                    for (var s = 0; s < SpanRiskArrayParser.ScenarioCount; s++)
                    {
                        var unitLossRat = EffectiveScenarioLossRatio(arr, s);
                        var prod = netLotsRat * unitLossRat;
                        scenarioTotals[s] = scenarioTotals[s].Add(ExactMoney.FromFraction(prod.Numerator, prod.Denominator, currency));
                    }

                    var delta = netLotsRat * ToRatio(arr.CompositeDelta);
                    netDelta += delta;
                    tierDeltas[arr.TierNumber] = tierDeltas.TryGetValue(arr.TierNumber, out var prev) ? prev + delta : delta;

                    var key = (arr.ExchangeCode, arr.ProductCode, arr.ContractCode);
                    if (arr.IsSpotMonth)
                        spotNetByContract[key] = spotNetByContract.TryGetValue(key, out var prevSpot) ? prevSpot + pos.NetLots : pos.NetLots;

                    if (pos.InstrumentKind == ExecutionInstrumentKind.FuturesOption)
                        optionNetByContract[key] = optionNetByContract.TryGetValue(key, out var prevOpt) ? prevOpt + pos.NetLots : pos.NetLots;
                }

                var bestIndex = -1;
                for (var s = 0; s < SpanRiskArrayParser.ScenarioCount; s++)
                {
                    if (scenarioTotals[s].CompareTo(scanningRisk) > 0)
                    {
                        scanningRisk = scenarioTotals[s];
                        bestIndex = s;
                    }
                }
                bindingScenario = bestIndex >= 0 ? $"scenario_{bestIndex + 1}" : "scenario_none";

                foreach (var netSpot in spotNetByContract.Values)
                {
                    var absSpot = AbsDecimal(netSpot);
                    if (absSpot.CompareTo(default) > 0)
                        deliveryCharge = deliveryCharge.Add(MoneyProduct(absSpot, ccParams.SpotMonthChargePerLot, currency));
                }

                // In net accounts, Short Option Minimum applies strictly to net short option exposure per contract.
                ExactDecimal netShortOptionLots = default;
                foreach (var netOpt in optionNetByContract.Values)
                {
                    if (netOpt.CompareTo(default) < 0)
                        netShortOptionLots += -netOpt;
                }
                if (netShortOptionLots.CompareTo(default) > 0)
                    somFloor = MoneyProduct(netShortOptionLots, ccParams.ShortOptionMinimumPerLot, currency);

                foreach (var tierRule in package.IntraSpreadTiers.Where(t => t.CombinedCommodityCode == group.Key))
                {
                    if (!tierDeltas.TryGetValue(tierRule.TierA, out var dA) || !tierDeltas.TryGetValue(tierRule.TierB, out var dB))
                        continue;
                    if (dA.Numerator.Sign * dB.Numerator.Sign >= 0) continue;
                    var absA = AbsRatio(dA);
                    var absB = AbsRatio(dB);
                    var matched = absA.CompareTo(absB) <= 0 ? absA : absB;
                    var charge = matched * ToRatio(tierRule.ChargePerSpread);
                    intraSpreadCharge = intraSpreadCharge.Add(ExactMoney.FromFraction(charge.Numerator, charge.Denominator, currency));
                    tierDeltas[tierRule.TierA] = dA.Numerator.Sign > 0 ? dA - matched : dA + matched;
                    tierDeltas[tierRule.TierB] = dB.Numerator.Sign > 0 ? dB - matched : dB + matched;
                }
            }

            ccStates[group.Key] = new CcState(group.Key, standaloneSum, scanningRisk, intraSpreadCharge, deliveryCharge, somFloor,
                netDelta, bindingScenario, zero, grossDirectMaint);
        }

        // Step 2: Inter-commodity spread credits (net accounts only), using exact SignedRatio arithmetic.
        if (!request.Scope.GrossPositionMargined)
        {
            var remainingDelta = ccStates.ToDictionary(kv => kv.Key, kv => kv.Value.InitialNetDelta, StringComparer.Ordinal);
            foreach (var creditRule in package.InterSpreadCredits)
            {
                if (!ccStates.TryGetValue(creditRule.GroupA, out var stateA) ||
                    !ccStates.TryGetValue(creditRule.GroupB, out var stateB))
                    continue;
                var remA = remainingDelta[creditRule.GroupA];
                var remB = remainingDelta[creditRule.GroupB];
                if (remA.Numerator.Sign * remB.Numerator.Sign >= 0) continue;

                var absInitA = AbsRatio(stateA.InitialNetDelta);
                var absInitB = AbsRatio(stateB.InitialNetDelta);
                if (absInitA.Numerator.IsZero || absInitB.Numerator.IsZero) continue;

                var absRemA = AbsRatio(remA);
                var absRemB = AbsRatio(remB);
                var ratioARat = ToRatio(creditRule.RatioA);
                var ratioBRat = ToRatio(creditRule.RatioB);

                var candA = absRemA * Reciprocal(ratioARat);
                var candB = absRemB * Reciprocal(ratioBRat);
                var spreadsExact = candA.CompareTo(candB) <= 0 ? candA : candB;

                var usedA = spreadsExact * ratioARat;
                var usedB = spreadsExact * ratioBRat;

                var rawCreditA = stateA.ScanningRisk.Scale(usedA * Reciprocal(absInitA)).Scale(creditRule.CreditRate);
                var rawCreditB = stateB.ScanningRisk.Scale(usedB * Reciprocal(absInitB)).Scale(creditRule.CreditRate);

                var availA = stateA.ScanningRisk.Subtract(stateA.InterCredit);
                var availB = stateB.ScanningRisk.Subtract(stateB.InterCredit);
                var appliedA = rawCreditA.CompareTo(availA) <= 0 ? rawCreditA : availA;
                var appliedB = rawCreditB.CompareTo(availB) <= 0 ? rawCreditB : availB;

                stateA.InterCredit = stateA.InterCredit.Add(appliedA);
                stateB.InterCredit = stateB.InterCredit.Add(appliedB);

                remainingDelta[creditRule.GroupA] = remA.Numerator.Sign > 0 ? remA - usedA : remA + usedA;
                remainingDelta[creditRule.GroupB] = remB.Numerator.Sign > 0 ? remB - usedB : remB + usedB;
            }
        }

        // Step 2b: Net-account NOV aggregation (gross accounts already applied per-leg NOV without cross-netting).
        var novByCc = new Dictionary<string, ExactMoney>(StringComparer.Ordinal);
        if (!request.Scope.GrossPositionMargined && package.NovPolicy == SpanNovPolicy.ApplyNovCreditUpToTotalRisk)
        {
            foreach (var (pos, arr) in mapped)
            {
                if (pos.InstrumentKind != ExecutionInstrumentKind.FuturesOption) continue;
                var nov = MoneyProduct(pos.NetLots, pos.OptionSettlementPrice!.Value, currency);
                novByCc[arr.CombinedCommodityCode] = novByCc.TryGetValue(arr.CombinedCommodityCode, out var prev) ? prev.Add(nov) : nov;
            }
        }

        // Step 3: Aggregate maintenance & initial requirements, round once at final payment total stage.
        var totalMaintExact = zero;
        var breakdowns = ImmutableArray.CreateBuilder<MarginGroupBreakdown>(ccStates.Count);
        var allComponents = ImmutableArray.CreateBuilder<MarginComponentAmount>();

        foreach (var state in ccStates.Values.OrderBy(s => s.GroupCode, StringComparer.Ordinal))
        {
            ExactMoney ccMaint;
            if (state.GrossDirectMaintenance is { } grossMaint)
            {
                ccMaint = grossMaint;
            }
            else
            {
                var preFloor = state.ScanningRisk.Add(state.IntraSpreadCharge).Add(state.DeliveryCharge).Subtract(state.InterCredit);
                if (preFloor.CompareTo(zero) < 0) preFloor = zero;
                var ccRisk = preFloor.CompareTo(state.ShortOptionMinimum) >= 0 ? preFloor : state.ShortOptionMinimum;
                ccMaint = ccRisk;
                if (package.NovPolicy == SpanNovPolicy.ApplyNovCreditUpToTotalRisk && novByCc.TryGetValue(state.GroupCode, out var nov))
                {
                    ccMaint = ccRisk.Subtract(nov);
                    if (ccMaint.CompareTo(zero) < 0) ccMaint = zero;
                }
            }
            totalMaintExact = totalMaintExact.Add(ccMaint);

            var groupComps = ImmutableArray.CreateBuilder<MarginComponentAmount>();
            var rScan = state.ScanningRisk.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString();
            var rIntra = state.IntraSpreadCharge.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString();
            var rDeliv = state.DeliveryCharge.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString();
            var rInter = state.InterCredit.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString();
            var rSom = state.ShortOptionMinimum.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal).ToExactString();
            var expl = $"Combined commodity {state.GroupCode}: scan={rScan}, intraSpread={rIntra}, delivery={rDeliv}, interCredit={rInter}, som={rSom}";
            if (expl.Length > 500) expl = expl[..500];
            groupComps.Add(new(ClearingMarginComponent.MaintenanceMargin, ccMaint.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal), state.GroupCode, expl));
            if (state.DeliveryCharge.CompareTo(zero) > 0)
                groupComps.Add(new(ClearingMarginComponent.DeliveryAddOn, state.DeliveryCharge.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal), state.GroupCode, "Spot/delivery month charge"));

            var roundedStandalone = state.StandaloneRequirement.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var roundedPortfolio = ccMaint.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            breakdowns.Add(new(state.GroupCode, roundedStandalone, roundedPortfolio, roundedPortfolio.Subtract(roundedStandalone),
                state.BindingScenario, groupComps.ToImmutable()));
            allComponents.AddRange(groupComps);
        }

        var totalMaint = totalMaintExact.RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
        var totalInitial = totalMaintExact.Scale(package.MaintenanceToInitialRatio).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
        allComponents.Add(new(ClearingMarginComponent.InitialMargin, totalInitial, null, $"Initial margin ({package.MaintenanceToInitialRatio}x maintenance)"));

        var inputSha = request.ComputeInputSha256();
        var outputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            resultKind = resultKind.ToString(),
            initialMargin = totalInitial.ToExactString(),
            maintenanceMargin = totalMaint.ToExactString(),
            currency = currency.Code,
            groups = breakdowns.Select(b => new { b.GroupCode, portfolio = b.PortfolioRequirement.ToExactString(), standalone = b.StandaloneRequirement.ToExactString(), b.BindingScenarioLabel })
        });

        var receipt = new MarginAssessmentReceipt(
            request.RequestId,
            Descriptor.AdapterId,
            MarginMethodFamily.CmeSpanLegacy,
            MethodVersion,
            package.ParameterSetVersion,
            SoftwareVersion,
            resultKind,
            request.Purpose,
            request.Scope,
            package.EffectiveDate,
            package.PublicationDate,
            request.ValuationAtUtc,
            request.KnowledgeCutoffUtc,
            currency,
            totalInitial,
            totalMaint,
            null,
            totalInitial,
            breakdowns.ToImmutable(),
            allComponents.ToImmutable(),
            [.. request.Positions.Select(p => p.PositionId)],
            inputSha,
            outputSha,
            [package.SourceDocument],
            isOfficialClearingStatement: false);

        return Task.FromResult(receipt);
    }

    private (ExactMoney Scan, int BestScenario) ScanSingleLeg(SignedRatio signedLots, SpanContractRiskArray arr, ReferenceKey currency)
    {
        var zero = ExactMoney.Parse("0", currency);
        var best = zero;
        var bestIdx = -1;
        for (var s = 0; s < SpanRiskArrayParser.ScenarioCount; s++)
        {
            var prod = signedLots * EffectiveScenarioLossRatio(arr, s);
            var loss = ExactMoney.FromFraction(prod.Numerator, prod.Denominator, currency);
            if (loss.CompareTo(best) > 0)
            {
                best = loss;
                bestIdx = s;
            }
        }
        return (best, bestIdx);
    }

    private SignedRatio EffectiveScenarioLossRatio(SpanContractRiskArray arr, int scenarioIndex)
    {
        var raw = ToRatio(arr.ScenarioLosses[scenarioIndex]);
        return scenarioIndex >= 14 ? raw * extremeCoverRatio : raw;
    }

    private static ExactMoney MoneyProduct(ExactDecimal a, ExactDecimal b, ReferenceKey currency)
    {
        var prod = ToRatio(a) * ToRatio(b);
        return ExactMoney.FromFraction(prod.Numerator, prod.Denominator, currency);
    }

    private static SignedRatio ToRatio(ExactDecimal d) => new(d.ScaledValue, ExactDecimal.WorkingScale);
    private static SignedRatio AbsRatio(SignedRatio r) => new(BigInteger.Abs(r.Numerator), r.Denominator);
    private static SignedRatio Negate(SignedRatio r) => new(-r.Numerator, r.Denominator);
    private static SignedRatio Reciprocal(SignedRatio r) => new(r.Denominator, r.Numerator);
    private static ExactDecimal AbsDecimal(ExactDecimal v) => v.CompareTo(default) < 0 ? -v : v;

    private sealed class CcState(
        string groupCode,
        ExactMoney standaloneRequirement,
        ExactMoney scanningRisk,
        ExactMoney intraSpreadCharge,
        ExactMoney deliveryCharge,
        ExactMoney shortOptionMinimum,
        SignedRatio initialNetDelta,
        string bindingScenario,
        ExactMoney interCredit,
        ExactMoney? grossDirectMaintenance)
    {
        public string GroupCode { get; } = groupCode;
        public ExactMoney StandaloneRequirement { get; } = standaloneRequirement;
        public ExactMoney ScanningRisk { get; } = scanningRisk;
        public ExactMoney IntraSpreadCharge { get; } = intraSpreadCharge;
        public ExactMoney DeliveryCharge { get; } = deliveryCharge;
        public ExactMoney ShortOptionMinimum { get; } = shortOptionMinimum;
        public SignedRatio InitialNetDelta { get; } = initialNetDelta;
        public string BindingScenario { get; } = bindingScenario;
        public ExactMoney InterCredit { get; set; } = interCredit;
        public ExactMoney? GrossDirectMaintenance { get; } = grossDirectMaintenance;
    }
}
