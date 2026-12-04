using System.Collections.Immutable;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.MarketData.Margin;

public enum MarginMethodFamily
{
    CmeSpanLegacy = 1,
    CmeSpan2,
    IceIrm1,
    IceIrm2,
    IsdaSimm,
    BilateralStandardizedSchedule,
    InternalScenarioScan
}

/// <summary>
/// Explicit provenance classification for every margin calculation receipt.
/// Synthetic proxies and internal estimates must never be presented as official clearing statements.
/// </summary>
public enum MarginResultKind
{
    InternalEstimate = 1,
    ExternalMethodologyCalculation,
    ExternalStatedRequirement,
    QualifiedLocalReproduction,
    SyntheticProxy
}

public enum MarginPurpose
{
    ActualPortfolio = 1,
    HypotheticalWhatIf
}

public enum MarginDirection
{
    Posted = 1,
    Received,
    ClearedAccountRequirement
}

public enum SimmRiskClass
{
    InterestRate = 1,
    CreditQualifying,
    CreditNonQualifying,
    Equity,
    Commodity,
    Fx
}

public enum SimmSensitivityKind
{
    Delta = 1,
    Vega,
    Curvature
}

public interface IMarginMethodologyAdapter
{
    MarginAdapterDescriptor Descriptor { get; }
    Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct);
}

public sealed record MarginAdapterDescriptor
{
    public string AdapterId { get; }
    public MarginMethodFamily MethodFamily { get; }
    public string MethodVersion { get; }
    public ImmutableArray<MarginResultKind> SupportedResultKinds { get; }
    public bool SupportsWhatIf { get; }
    public bool RequiresExternalEntitlement { get; }
    public string Notice { get; }

    public MarginAdapterDescriptor(
        string adapterId,
        MarginMethodFamily methodFamily,
        string methodVersion,
        ImmutableArray<MarginResultKind> supportedResultKinds,
        bool supportsWhatIf,
        bool requiresExternalEntitlement,
        string notice)
    {
        if (!ConnectorValidation.IsCode(adapterId) || !Enum.IsDefined(methodFamily) ||
            !ConnectorValidation.IsVersion(methodVersion) ||
            supportedResultKinds.IsDefaultOrEmpty ||
            supportedResultKinds.Any(k => !Enum.IsDefined(k)) ||
            supportedResultKinds.Distinct().Count() != supportedResultKinds.Length ||
            string.IsNullOrWhiteSpace(notice) || notice.Length > 500)
            throw new MarketDataException("margin_adapter_descriptor", "Supply explicit adapter id, method family/version, supported result kinds and notice.");
        if ((supportedResultKinds.Contains(MarginResultKind.ExternalMethodologyCalculation) ||
             supportedResultKinds.Contains(MarginResultKind.ExternalStatedRequirement)) && !requiresExternalEntitlement)
            throw new MarketDataException("margin_adapter_descriptor", "External margin adapters must declare that external entitlement is required.");
        AdapterId = adapterId;
        MethodFamily = methodFamily;
        MethodVersion = methodVersion;
        SupportedResultKinds = supportedResultKinds;
        SupportsWhatIf = supportsWhatIf;
        RequiresExternalEntitlement = requiresExternalEntitlement;
        Notice = notice;
    }
}

public sealed record MarginAccountScope
{
    public ReferenceKey LegalEntity { get; }
    public string? ClearingHouseCode { get; }
    public string? ClearingFirmCode { get; }
    public ReferenceKey? Counterparty { get; }
    public string AccountCode { get; }
    public ClearingAccountClass? AccountClass { get; }
    public string ProgramCode { get; }
    public string ProgramVersion { get; }
    public MarginDirection Direction { get; }
    public bool GrossPositionMargined { get; }

    public MarginAccountScope(
        ReferenceKey legalEntity,
        string? clearingHouseCode,
        string? clearingFirmCode,
        ReferenceKey? counterparty,
        string accountCode,
        ClearingAccountClass? accountClass,
        string programCode,
        string programVersion,
        MarginDirection direction,
        bool grossPositionMargined)
    {
        Money.RequireKey(legalEntity);
        if (counterparty is { } cp) Money.RequireKey(cp);
        if (!ConnectorValidation.IsCode(accountCode) || !ConnectorValidation.IsCode(programCode) ||
            !ConnectorValidation.IsVersion(programVersion) || !Enum.IsDefined(direction))
            throw new MarketDataException("margin_scope", "Supply explicit legal entity, account, program version and margin direction.");
        if (direction == MarginDirection.ClearedAccountRequirement)
        {
            if (!ConnectorValidation.IsCode(clearingHouseCode) || !ConnectorValidation.IsCode(clearingFirmCode) ||
                accountClass is null || !Enum.IsDefined(accountClass.Value))
                throw new MarketDataException("margin_scope", "Cleared margin requires explicit clearing house, clearing firm and account segregation class.");
        }
        else
        {
            if (counterparty is null)
                throw new MarketDataException("margin_scope", "Bilateral posted/received margin requires an explicit counterparty reference.");
        }
        LegalEntity = legalEntity;
        ClearingHouseCode = clearingHouseCode;
        ClearingFirmCode = clearingFirmCode;
        Counterparty = counterparty;
        AccountCode = accountCode;
        AccountClass = accountClass;
        ProgramCode = programCode;
        ProgramVersion = programVersion;
        Direction = direction;
        GrossPositionMargined = grossPositionMargined;
    }
}

public sealed record MarginPositionItem
{
    public Guid PositionId { get; }
    public Guid TradeId { get; }
    public Guid BindingId { get; }
    public string ExchangeCode { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public ExecutionInstrumentKind InstrumentKind { get; }
    public ExecutionOptionRight? OptionRight { get; }
    public ExactDecimal? StrikePrice { get; }
    public string OffsetGroupCode { get; }
    public ExactDecimal NetLots { get; }
    public ExactDecimal LongLots { get; }
    public ExactDecimal ShortLots { get; }
    public ExactDecimal? UnderlyingPrice { get; }
    public ExactDecimal? OptionSettlementPrice { get; }
    public ExactMoney? NotionalAmount { get; }
    public string? AssetClassCode { get; }
    public string? MaturityBucketCode { get; }

    public MarginPositionItem(
        Guid positionId,
        Guid tradeId,
        Guid bindingId,
        string exchangeCode,
        string productCode,
        string contractCode,
        string maturityPeriod,
        ExecutionInstrumentKind instrumentKind,
        ExecutionOptionRight? optionRight,
        ExactDecimal? strikePrice,
        string offsetGroupCode,
        ExactDecimal netLots,
        ExactDecimal longLots,
        ExactDecimal shortLots,
        ExactDecimal? underlyingPrice = null,
        ExactDecimal? optionSettlementPrice = null,
        ExactMoney? notionalAmount = null,
        string? assetClassCode = null,
        string? maturityBucketCode = null)
    {
        if (positionId == Guid.Empty || tradeId == Guid.Empty || bindingId == Guid.Empty ||
            !ConnectorValidation.IsCode(exchangeCode) || !ConnectorValidation.IsCode(productCode) ||
            !ConnectorValidation.IsCode(contractCode) || !ConnectorValidation.IsMaturityPeriod(maturityPeriod) ||
            !Enum.IsDefined(instrumentKind) || !ConnectorValidation.IsCode(offsetGroupCode) ||
            longLots.CompareTo(default) < 0 || shortLots.CompareTo(default) < 0 ||
            netLots != (longLots - shortLots))
            throw new MarketDataException("margin_position", "Margin position requires exact IDs, contract codes, offset group and coherent long/short/net lots.");
        if (instrumentKind == ExecutionInstrumentKind.FuturesOption && (optionRight is null || !Enum.IsDefined(optionRight.Value) || strikePrice is null))
            throw new MarketDataException("margin_position", "Futures option margin position requires an explicit right and strike.");
        if (instrumentKind != ExecutionInstrumentKind.FuturesOption && (optionRight is not null || strikePrice is not null || optionSettlementPrice is not null))
            throw new MarketDataException("margin_position", "Non-option margin position cannot carry option right, strike or option settlement price.");
        if (optionSettlementPrice is not null && optionSettlementPrice.Value.CompareTo(default) < 0)
            throw new MarketDataException("margin_position", "Option settlement price must be nonnegative.");
        if (assetClassCode is not null && !ConnectorValidation.IsCode(assetClassCode))
            throw new MarketDataException("margin_position", "Asset class code must be valid when supplied.");
        if (maturityBucketCode is not null && !ConnectorValidation.IsCode(maturityBucketCode))
            throw new MarketDataException("margin_position", "Maturity bucket code must be valid when supplied.");

        PositionId = positionId;
        TradeId = tradeId;
        BindingId = bindingId;
        ExchangeCode = exchangeCode;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        InstrumentKind = instrumentKind;
        OptionRight = optionRight;
        StrikePrice = strikePrice;
        OffsetGroupCode = offsetGroupCode;
        NetLots = netLots;
        LongLots = longLots;
        ShortLots = shortLots;
        UnderlyingPrice = underlyingPrice;
        OptionSettlementPrice = optionSettlementPrice;
        NotionalAmount = notionalAmount;
        AssetClassCode = assetClassCode;
        MaturityBucketCode = maturityBucketCode;
    }
}

public sealed record MarginSensitivityItem
{
    public Guid PositionId { get; }
    public SimmRiskClass RiskClass { get; }
    public SimmSensitivityKind SensitivityKind { get; }
    public string BucketCode { get; }
    public string Qualifier { get; }
    public string Label1 { get; }
    public string? Label2 { get; }
    public ExactMoney Amount { get; }

    public MarginSensitivityItem(
        Guid positionId,
        SimmRiskClass riskClass,
        SimmSensitivityKind sensitivityKind,
        string bucketCode,
        string qualifier,
        string label1,
        string? label2,
        ExactMoney amount)
    {
        if (positionId == Guid.Empty || !Enum.IsDefined(riskClass) || !Enum.IsDefined(sensitivityKind) ||
            !ConnectorValidation.IsCode(bucketCode) || !ConnectorValidation.IsCode(qualifier) ||
            !ConnectorValidation.IsCode(label1) || (label2 is not null && !ConnectorValidation.IsCode(label2)) ||
            amount is null)
            throw new MarketDataException("margin_sensitivity", "Sensitivity item requires exact position, risk class, kind, bucket, qualifier, tenor label and exact money amount.");
        PositionId = positionId;
        RiskClass = riskClass;
        SensitivityKind = sensitivityKind;
        BucketCode = bucketCode;
        Qualifier = qualifier;
        Label1 = label1;
        Label2 = label2;
        Amount = amount;
    }
}

public sealed record MarginCalculationRequest
{
    public Guid RequestId { get; }
    public MarginAccountScope Scope { get; }
    public MarginMethodFamily MethodFamily { get; }
    public string MethodVersion { get; }
    public string ParameterSetVersion { get; }
    public MarginPurpose Purpose { get; }
    public DateOnly EffectiveDate { get; }
    public DateTimeOffset ValuationAtUtc { get; }
    public DateTimeOffset KnowledgeCutoffUtc { get; }
    public ReferenceKey CalculationCurrency { get; }
    public CashRoundingConvention Rounding { get; }
    public bool AllowSyntheticProxy { get; }
    public ImmutableArray<MarginPositionItem> Positions { get; }
    public ImmutableArray<MarginSensitivityItem> Sensitivities { get; }

    public MarginCalculationRequest(
        Guid requestId,
        MarginAccountScope scope,
        MarginMethodFamily methodFamily,
        string methodVersion,
        string parameterSetVersion,
        MarginPurpose purpose,
        DateOnly effectiveDate,
        DateTimeOffset valuationAtUtc,
        DateTimeOffset knowledgeCutoffUtc,
        ReferenceKey calculationCurrency,
        CashRoundingConvention rounding,
        bool allowSyntheticProxy,
        ImmutableArray<MarginPositionItem> positions,
        ImmutableArray<MarginSensitivityItem> sensitivities)
    {
        Money.RequireKey(calculationCurrency);
        if (requestId == Guid.Empty || scope is null || !Enum.IsDefined(methodFamily) ||
            !ConnectorValidation.IsVersion(methodVersion) || !ConnectorValidation.IsVersion(parameterSetVersion) ||
            !Enum.IsDefined(purpose) || !ConnectorValidation.IsSupportedDate(effectiveDate) ||
            !ConnectorValidation.IsStrictUtc(valuationAtUtc) || !ConnectorValidation.IsStrictUtc(knowledgeCutoffUtc) ||
            rounding is null || positions.IsDefault || positions.Any(p => p is null) ||
            sensitivities.IsDefault || sensitivities.Any(s => s is null))
            throw new MarketDataException("margin_request", "Supply explicit request id, scope, method/parameter versions, UTC timestamps, currency, rounding and positions.");
        rounding.Require(calculationCurrency, CashRoundingStage.PaymentTotal);
        if (positions.Select(p => p.PositionId).Distinct().Count() != positions.Length)
            throw new MarketDataException("margin_request", "Margin request positions must have distinct position identities.");

        RequestId = requestId;
        Scope = scope;
        MethodFamily = methodFamily;
        MethodVersion = methodVersion;
        ParameterSetVersion = parameterSetVersion;
        Purpose = purpose;
        EffectiveDate = effectiveDate;
        ValuationAtUtc = valuationAtUtc;
        KnowledgeCutoffUtc = knowledgeCutoffUtc;
        CalculationCurrency = calculationCurrency;
        Rounding = rounding;
        AllowSyntheticProxy = allowSyntheticProxy;
        Positions = positions;
        Sensitivities = sensitivities;
    }

    public string ComputeInputSha256()
    {
        var canonical = new
        {
            requestId = RequestId,
            methodFamily = MethodFamily.ToString(),
            methodVersion = MethodVersion,
            parameterSetVersion = ParameterSetVersion,
            purpose = Purpose.ToString(),
            effectiveDate = EffectiveDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            valuationAtUtc = ConnectorValidation.FormatUtc(ValuationAtUtc),
            knowledgeCutoffUtc = ConnectorValidation.FormatUtc(KnowledgeCutoffUtc),
            currency = new
            {
                catalogId = CalculationCurrency.Revision.CatalogId,
                revisionId = CalculationCurrency.Revision.RevisionId,
                code = CalculationCurrency.Code
            },
            rounding = new
            {
                currency = Rounding.Currency.Code,
                increment = Rounding.Increment.ToString(),
                tieRule = Rounding.TieRule.ToString(),
                stage = Rounding.Stage.ToString()
            },
            allowSyntheticProxy = AllowSyntheticProxy,
            scope = new
            {
                legalEntityCatalogId = Scope.LegalEntity.Revision.CatalogId,
                legalEntityRevisionId = Scope.LegalEntity.Revision.RevisionId,
                legalEntity = Scope.LegalEntity.Code,
                Scope.ClearingHouseCode,
                Scope.ClearingFirmCode,
                counterpartyCatalogId = Scope.Counterparty?.Revision.CatalogId,
                counterpartyRevisionId = Scope.Counterparty?.Revision.RevisionId,
                counterparty = Scope.Counterparty?.Code,
                Scope.AccountCode,
                accountClass = Scope.AccountClass?.ToString(),
                Scope.ProgramCode,
                Scope.ProgramVersion,
                direction = Scope.Direction.ToString(),
                Scope.GrossPositionMargined
            },
            positions = Positions.OrderBy(p => p.PositionId).Select(p => new
            {
                p.PositionId, p.TradeId, p.BindingId,
                p.ExchangeCode, p.ProductCode, p.ContractCode, p.MaturityPeriod,
                kind = p.InstrumentKind.ToString(), right = p.OptionRight?.ToString(),
                strike = p.StrikePrice?.ToString(), p.OffsetGroupCode,
                netLots = p.NetLots.ToString(), longLots = p.LongLots.ToString(), shortLots = p.ShortLots.ToString(),
                underlyingPrice = p.UnderlyingPrice?.ToString(),
                optionSettlementPrice = p.OptionSettlementPrice?.ToString(),
                notional = p.NotionalAmount?.ToExactString(),
                notionalCurrency = p.NotionalAmount?.Currency.Code,
                p.AssetClassCode, p.MaturityBucketCode
            }),
            sensitivities = Sensitivities
                .OrderBy(s => s.PositionId)
                .ThenBy(s => s.RiskClass)
                .ThenBy(s => s.SensitivityKind)
                .ThenBy(s => s.BucketCode, StringComparer.Ordinal)
                .ThenBy(s => s.Qualifier, StringComparer.Ordinal)
                .ThenBy(s => s.Label1, StringComparer.Ordinal)
                .ThenBy(s => s.Label2 ?? "", StringComparer.Ordinal)
                .ThenBy(s => s.Amount.Currency.Code, StringComparer.Ordinal)
                .ThenBy(s => s.Amount.ToExactString(), StringComparer.Ordinal)
                .Select(s => new
                {
                    s.PositionId, riskClass = s.RiskClass.ToString(), kind = s.SensitivityKind.ToString(),
                    s.BucketCode, s.Qualifier, s.Label1, s.Label2, amount = s.Amount.ToExactString(),
                    currencyCatalogId = s.Amount.Currency.Revision.CatalogId,
                    currencyRevisionId = s.Amount.Currency.Revision.RevisionId,
                    currency = s.Amount.Currency.Code
                })
        };
        return ConnectorValidation.CanonicalJsonSha256(canonical);
    }
}

public sealed record MarginComponentAmount
{
    public ClearingMarginComponent Component { get; }
    public ExactMoney Amount { get; }
    public string? GroupCode { get; }
    public string Explanation { get; }

    public MarginComponentAmount(ClearingMarginComponent component, ExactMoney amount, string? groupCode, string explanation)
    {
        if (!Enum.IsDefined(component) || amount is null ||
            (groupCode is not null && !ConnectorValidation.IsCode(groupCode)) ||
            string.IsNullOrWhiteSpace(explanation) || explanation.Length > 500)
            throw new MarketDataException("margin_receipt", "Margin component requires a valid component kind, exact money amount, optional valid group code and explanation.");
        Component = component;
        Amount = amount;
        GroupCode = groupCode;
        Explanation = explanation;
    }
}

public sealed record MarginGroupBreakdown
{
    public string GroupCode { get; }
    public ExactMoney StandaloneRequirement { get; }
    public ExactMoney PortfolioRequirement { get; }
    public ExactMoney SignedOffsetDifference { get; }
    public string? BindingScenarioLabel { get; }
    public ImmutableArray<MarginComponentAmount> Components { get; }

    public MarginGroupBreakdown(
        string groupCode,
        ExactMoney standaloneRequirement,
        ExactMoney portfolioRequirement,
        ExactMoney signedOffsetDifference,
        string? bindingScenarioLabel,
        ImmutableArray<MarginComponentAmount> components)
    {
        if (!ConnectorValidation.IsCode(groupCode) ||
            standaloneRequirement is null || portfolioRequirement is null || signedOffsetDifference is null ||
            standaloneRequirement.Currency != portfolioRequirement.Currency ||
            signedOffsetDifference.Currency != portfolioRequirement.Currency ||
            components.IsDefault || components.Any(c => c is null || c.Amount.Currency != portfolioRequirement.Currency))
            throw new MarketDataException("margin_receipt", "Margin group breakdown requires coherent currency and non-null components.");
        var zero = ExactMoney.Parse("0", portfolioRequirement.Currency);
        if (standaloneRequirement.CompareTo(zero) < 0 || portfolioRequirement.CompareTo(zero) < 0)
            throw new MarketDataException("margin_receipt", "Group standalone and portfolio requirements must be nonnegative.");
        if (signedOffsetDifference.CompareTo(portfolioRequirement.Subtract(standaloneRequirement)) != 0)
            throw new MarketDataException("margin_receipt", "Group signed offset difference must equal PortfolioRequirement minus StandaloneRequirement.");
        GroupCode = groupCode;
        StandaloneRequirement = standaloneRequirement;
        PortfolioRequirement = portfolioRequirement;
        SignedOffsetDifference = signedOffsetDifference;
        BindingScenarioLabel = bindingScenarioLabel;
        Components = components;
    }
}

public sealed record MarginAssessmentReceipt
{
    public Guid RequestId { get; }
    public string AdapterId { get; }
    public MarginMethodFamily MethodFamily { get; }
    public string MethodVersion { get; }
    public string ParameterSetVersion { get; }
    public string SoftwareVersion { get; }
    public MarginResultKind ResultKind { get; }
    public MarginPurpose Purpose { get; }
    public MarginAccountScope Scope { get; }
    public DateOnly EffectiveDate { get; }
    public DateOnly PublicationDate { get; }
    public DateTimeOffset ValuationAtUtc { get; }
    public DateTimeOffset KnowledgeCutoffUtc { get; }
    public ReferenceKey CalculationCurrency { get; }
    public ExactMoney InitialMargin { get; }
    public ExactMoney? MaintenanceMargin { get; }
    public ExactMoney? IntermediaryAddOn { get; }
    public ExactMoney TotalRequirement { get; }
    public ImmutableArray<MarginGroupBreakdown> GroupBreakdowns { get; }
    public ImmutableArray<MarginComponentAmount> Components { get; }
    public ImmutableArray<Guid> CoveredPositionIds { get; }
    public string InputSha256 { get; }
    public string OutputSha256 { get; }
    public ImmutableArray<ConnectorEvidenceDocument> SourceDocuments { get; }
    public bool IsOfficialClearingStatement { get; }

    public MarginAssessmentReceipt(
        Guid requestId,
        string adapterId,
        MarginMethodFamily methodFamily,
        string methodVersion,
        string parameterSetVersion,
        string softwareVersion,
        MarginResultKind resultKind,
        MarginPurpose purpose,
        MarginAccountScope scope,
        DateOnly effectiveDate,
        DateOnly publicationDate,
        DateTimeOffset valuationAtUtc,
        DateTimeOffset knowledgeCutoffUtc,
        ReferenceKey calculationCurrency,
        ExactMoney initialMargin,
        ExactMoney? maintenanceMargin,
        ExactMoney? intermediaryAddOn,
        ExactMoney totalRequirement,
        ImmutableArray<MarginGroupBreakdown> groupBreakdowns,
        ImmutableArray<MarginComponentAmount> components,
        ImmutableArray<Guid> coveredPositionIds,
        string inputSha256,
        string outputSha256,
        ImmutableArray<ConnectorEvidenceDocument> sourceDocuments,
        bool isOfficialClearingStatement)
    {
        Money.RequireKey(calculationCurrency);
        if (requestId == Guid.Empty || !ConnectorValidation.IsCode(adapterId) ||
            !Enum.IsDefined(methodFamily) || !ConnectorValidation.IsVersion(methodVersion) ||
            !ConnectorValidation.IsVersion(parameterSetVersion) || !ConnectorValidation.IsVersion(softwareVersion) ||
            !Enum.IsDefined(resultKind) || !Enum.IsDefined(purpose) || scope is null ||
            !ConnectorValidation.IsSupportedDate(effectiveDate) || !ConnectorValidation.IsSupportedDate(publicationDate) ||
            !ConnectorValidation.IsStrictUtc(valuationAtUtc) || !ConnectorValidation.IsStrictUtc(knowledgeCutoffUtc) ||
            initialMargin is null || totalRequirement is null ||
            initialMargin.Currency != calculationCurrency || totalRequirement.Currency != calculationCurrency ||
            (maintenanceMargin is not null && maintenanceMargin.Currency != calculationCurrency) ||
            (intermediaryAddOn is not null && intermediaryAddOn.Currency != calculationCurrency) ||
            groupBreakdowns.IsDefault || groupBreakdowns.Any(g => g is null || g.PortfolioRequirement.Currency != calculationCurrency) ||
            groupBreakdowns.Select(g => g.GroupCode).Distinct(StringComparer.Ordinal).Count() != groupBreakdowns.Length ||
            components.IsDefault || components.Any(c => c is null || c.Amount.Currency != calculationCurrency) ||
            coveredPositionIds.IsDefault || coveredPositionIds.Any(id => id == Guid.Empty) ||
            coveredPositionIds.Distinct().Count() != coveredPositionIds.Length ||
            sourceDocuments.IsDefault || sourceDocuments.Any(d => d is null) ||
            !ConnectorValidation.IsSha256(inputSha256) || !ConnectorValidation.IsSha256(outputSha256))
            throw new MarketDataException("margin_receipt", "Margin assessment receipt requires coherent currency, distinct non-null groups/positions, provenance, dates and SHA-256 digests.");
        if (isOfficialClearingStatement && resultKind != MarginResultKind.ExternalStatedRequirement)
            throw new MarketDataException("margin_receipt", "Only ExternalStatedRequirement receipts may be marked as official clearing statements.");
        var zero = ExactMoney.Parse("0", calculationCurrency);
        if (initialMargin.CompareTo(zero) < 0 || totalRequirement.CompareTo(zero) < 0 ||
            (maintenanceMargin is not null && maintenanceMargin.CompareTo(zero) < 0) ||
            (intermediaryAddOn is not null && intermediaryAddOn.CompareTo(zero) < 0))
            throw new MarketDataException("margin_receipt", "Initial, maintenance, add-on and total margin requirements must be nonnegative.");

        RequestId = requestId;
        AdapterId = adapterId;
        MethodFamily = methodFamily;
        MethodVersion = methodVersion;
        ParameterSetVersion = parameterSetVersion;
        SoftwareVersion = softwareVersion;
        ResultKind = resultKind;
        Purpose = purpose;
        Scope = scope;
        EffectiveDate = effectiveDate;
        PublicationDate = publicationDate;
        ValuationAtUtc = valuationAtUtc;
        KnowledgeCutoffUtc = knowledgeCutoffUtc;
        CalculationCurrency = calculationCurrency;
        InitialMargin = initialMargin;
        MaintenanceMargin = maintenanceMargin;
        IntermediaryAddOn = intermediaryAddOn;
        TotalRequirement = totalRequirement;
        GroupBreakdowns = groupBreakdowns;
        Components = components;
        CoveredPositionIds = coveredPositionIds;
        InputSha256 = inputSha256;
        OutputSha256 = outputSha256;
        SourceDocuments = sourceDocuments;
        IsOfficialClearingStatement = isOfficialClearingStatement;
    }
}
