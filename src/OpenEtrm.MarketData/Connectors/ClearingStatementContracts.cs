using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Connectors;

public enum ClearingAccountClass
{
    CustomerSegregated = 1,
    HouseProprietary,
    Omnibus,
    ClearedSwapsCustomer
}

public enum ClearingMarginComponent
{
    InitialMargin = 1,
    MaintenanceMargin,
    VariationMargin,
    IntermediaryAddOn,
    DeliveryAddOn,
    ConcentrationAddOn,
    LiquidityAddOn,
    OptionPremium
}

public enum PositionReconciliationStatus
{
    Matched = 1,
    QuantityMismatch,
    PriceMismatch,
    VariationMarginMismatch,
    MissingInStatement,
    MissingInBook
}

public enum ClearingReconciliationStatus
{
    Matched = 1,
    VarianceObserved,
    CoverageIncomplete
}

public interface IClearingStatementConnector
{
    ConnectorDescriptor Descriptor { get; }
    Task<ClearingStatementBatch> FetchStatementsAsync(ClearingStatementQuery query, CancellationToken ct);
}

public sealed record ClearingStatementQuery
{
    public Guid RequestId { get; }
    public string ClearingHouseCode { get; }
    public string ClearingFirmCode { get; }
    public string AccountCode { get; }
    public DateOnly BusinessDate { get; }
    public int MaximumStatements { get; }

    public ClearingStatementQuery(
        Guid requestId,
        string clearingHouseCode,
        string clearingFirmCode,
        string accountCode,
        DateOnly businessDate,
        int maximumStatements)
    {
        if (requestId == Guid.Empty || !ConnectorValidation.IsCode(clearingHouseCode) ||
            !ConnectorValidation.IsCode(clearingFirmCode) || !ConnectorValidation.IsCode(accountCode) ||
            !ConnectorValidation.IsSupportedDate(businessDate) || maximumStatements is < 1 or > 256)
            throw new MarketDataException("connector_query", "Supply explicit clearing house, clearing firm, account, business date and bounded statement count.");
        RequestId = requestId;
        ClearingHouseCode = clearingHouseCode;
        ClearingFirmCode = clearingFirmCode;
        AccountCode = accountCode;
        BusinessDate = businessDate;
        MaximumStatements = maximumStatements;
    }
}

public sealed record ClearingStatementPosition
{
    public string ExchangeCode { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public ExecutionInstrumentKind InstrumentKind { get; }
    public ExecutionOptionRight? OptionRight { get; }
    public ExactDecimal? StrikePrice { get; }
    public ExactDecimal LongLots { get; }
    public ExactDecimal ShortLots { get; }
    public ExactDecimal NetLots => LongLots - ShortLots;
    public ExactDecimal SettlementPrice { get; }
    public string CurrencyCode { get; }
    public ExactDecimal? VariationMarginAmount { get; }

    public string ContractKey =>
        $"{ExchangeCode}|{ProductCode}|{ContractCode}|{MaturityPeriod}|{InstrumentKind}|{OptionRight?.ToString() ?? ""}|{StrikePrice?.ToString() ?? ""}";

    public ClearingStatementPosition(
        string exchangeCode,
        string productCode,
        string contractCode,
        string maturityPeriod,
        ExecutionInstrumentKind instrumentKind,
        ExecutionOptionRight? optionRight,
        ExactDecimal? strikePrice,
        ExactDecimal longLots,
        ExactDecimal shortLots,
        ExactDecimal settlementPrice,
        string currencyCode,
        ExactDecimal? variationMarginAmount)
    {
        if (!ConnectorValidation.IsCode(exchangeCode) || !ConnectorValidation.IsCode(productCode) ||
            !ConnectorValidation.IsCode(contractCode) || !ConnectorValidation.IsMaturityPeriod(maturityPeriod) ||
            !Enum.IsDefined(instrumentKind) ||
            longLots.CompareTo(default) < 0 || shortLots.CompareTo(default) < 0 ||
            !ConnectorValidation.IsIsoCurrency(currencyCode))
            throw Error("Supply explicit exchange, product, contract, maturity, instrument kind, nonnegative lots and currency.");
        if (optionRight is not null && !Enum.IsDefined(optionRight.Value))
            throw Error("Select a supported option right.");
        if (instrumentKind == ExecutionInstrumentKind.FuturesOption && (optionRight is null || strikePrice is null))
            throw Error("Option position requires an explicit right and strike.");
        if (instrumentKind != ExecutionInstrumentKind.FuturesOption && (optionRight is not null || strikePrice is not null))
            throw Error("Non-option position cannot declare an option right or strike.");

        ExchangeCode = exchangeCode;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        InstrumentKind = instrumentKind;
        OptionRight = optionRight;
        StrikePrice = strikePrice;
        LongLots = longLots;
        ShortLots = shortLots;
        SettlementPrice = settlementPrice;
        CurrencyCode = currencyCode;
        VariationMarginAmount = variationMarginAmount;
    }

    private static MarketDataException Error(string message) => new("clearing_statement", message);
}

public sealed record ClearingMarginRequirementLine
{
    public ClearingMarginComponent Component { get; }
    public string CurrencyCode { get; }
    public ExactDecimal Amount { get; }
    public string MethodCode { get; }
    public string? ProgramCode { get; }

    public ClearingMarginRequirementLine(
        ClearingMarginComponent component,
        string currencyCode,
        ExactDecimal amount,
        string methodCode,
        string? programCode)
    {
        if (!Enum.IsDefined(component) || !ConnectorValidation.IsIsoCurrency(currencyCode) ||
            !ConnectorValidation.IsCode(methodCode) ||
            (programCode is not null && !ConnectorValidation.IsCode(programCode)))
            throw new MarketDataException("clearing_statement", "Supply explicit margin component, currency, method and optional program code.");
        if (component is not (ClearingMarginComponent.VariationMargin or ClearingMarginComponent.OptionPremium) &&
            amount.CompareTo(default) < 0)
            throw new MarketDataException("clearing_statement", "Initial, maintenance and add-on margin requirements must be nonnegative.");
        Component = component;
        CurrencyCode = currencyCode;
        Amount = amount;
        MethodCode = methodCode;
        ProgramCode = programCode;
    }
}

public sealed record ExternalClearingStatement
{
    public string StatementId { get; }
    public int RevisionNumber { get; }
    public string? PredecessorStatementId { get; }
    public string ClearingHouseCode { get; }
    public string ClearingFirmCode { get; }
    public string AccountCode { get; }
    public ClearingAccountClass AccountClass { get; }
    public DateOnly BusinessDate { get; }
    public DateTimeOffset AsOfUtc { get; }
    public string SourceVersion { get; }
    public string DocumentSha256 { get; }
    public ImmutableArray<ClearingStatementPosition> Positions { get; }
    public ImmutableArray<ClearingMarginRequirementLine> Requirements { get; }

    public ExternalClearingStatement(
        string statementId,
        int revisionNumber,
        string? predecessorStatementId,
        string clearingHouseCode,
        string clearingFirmCode,
        string accountCode,
        ClearingAccountClass accountClass,
        DateOnly businessDate,
        DateTimeOffset asOfUtc,
        string sourceVersion,
        string documentSha256,
        ImmutableArray<ClearingStatementPosition> positions,
        ImmutableArray<ClearingMarginRequirementLine> requirements)
    {
        if (!ConnectorValidation.IsCode(statementId) || revisionNumber < 1 ||
            (predecessorStatementId is not null && !ConnectorValidation.IsCode(predecessorStatementId)) ||
            !ConnectorValidation.IsCode(clearingHouseCode) || !ConnectorValidation.IsCode(clearingFirmCode) ||
            !ConnectorValidation.IsCode(accountCode) || !Enum.IsDefined(accountClass) ||
            !ConnectorValidation.IsSupportedDate(businessDate) || !ConnectorValidation.IsStrictUtc(asOfUtc) ||
            !ConnectorValidation.IsVersion(sourceVersion) || !ConnectorValidation.IsSha256(documentSha256) ||
            positions.IsDefault || positions.Any(p => p is null) ||
            requirements.IsDefault || requirements.Any(r => r is null))
            throw new MarketDataException("clearing_statement", "Supply explicit clearing statement identity, account segregation class, UTC instant, positions and requirements.");
        if (positions.Select(p => p.ContractKey).Distinct(StringComparer.Ordinal).Count() != positions.Length)
            throw new MarketDataException("clearing_statement", "Clearing statement contains duplicate contract positions.");
        if (requirements.Select(r => (r.Component, r.CurrencyCode)).Distinct().Count() != requirements.Length)
            throw new MarketDataException("clearing_statement", "Clearing statement contains duplicate (component, currency) requirement lines.");

        StatementId = statementId;
        RevisionNumber = revisionNumber;
        PredecessorStatementId = predecessorStatementId;
        ClearingHouseCode = clearingHouseCode;
        ClearingFirmCode = clearingFirmCode;
        AccountCode = accountCode;
        AccountClass = accountClass;
        BusinessDate = businessDate;
        AsOfUtc = asOfUtc;
        SourceVersion = sourceVersion;
        DocumentSha256 = documentSha256;
        Positions = positions;
        Requirements = requirements;
    }
}

public sealed record ClearingStatementBatch
{
    public ConnectorBatchReceipt Receipt { get; }
    public ImmutableArray<ExternalClearingStatement> Statements { get; }

    public ClearingStatementBatch(ConnectorBatchReceipt receipt, ImmutableArray<ExternalClearingStatement> statements)
    {
        if (receipt is null || statements.IsDefault || statements.Any(s => s is null))
            throw new MarketDataException("connector_batch", "Clearing statement batch requires a receipt and non-null statements.");
        if (statements.Select(s => (s.StatementId, s.RevisionNumber)).Distinct().Count() != statements.Length)
            throw new MarketDataException("connector_batch", "Clearing statement batch contains duplicate (statementId, revisionNumber) entries.");
        Receipt = receipt;
        Statements = statements;
    }
}

public sealed record PositionReconciliationLine(
    string ContractKey,
    PositionReconciliationStatus Status,
    ExactDecimal? StatementLongLots,
    ExactDecimal? StatementShortLots,
    ExactDecimal? BookLongLots,
    ExactDecimal? BookShortLots,
    ExactDecimal? StatementPrice,
    ExactDecimal? BookPrice,
    ExactDecimal? StatementVariationMargin = null,
    ExactDecimal? BookVariationMargin = null);

public sealed record MarginReconciliationLine(
    ClearingMarginComponent Component,
    string CurrencyCode,
    ExactDecimal? StatedAmount,
    ExactDecimal? AssessedAmount,
    ExactDecimal? Variance,
    bool Matched,
    bool CoverageComplete);

public sealed record ClearingStatementReconciliationReport(
    string StatementId,
    int RevisionNumber,
    string ClearingHouseCode,
    string ClearingFirmCode,
    string AccountCode,
    ClearingAccountClass AccountClass,
    DateOnly BusinessDate,
    ClearingReconciliationStatus Status,
    ImmutableArray<PositionReconciliationLine> PositionDifferences,
    ImmutableArray<MarginReconciliationLine> MarginDifferences);

/// <summary>
/// Reconciles an external clearing statement against booked positions and assessed margin without
/// substituting an internal estimate for an external requirement or hiding missing coverage.
/// </summary>
public static class ClearingStatementReconciler
{
    public static ClearingStatementReconciliationReport Reconcile(
        ExternalClearingStatement statement,
        string expectedClearingHouseCode,
        string expectedClearingFirmCode,
        string expectedAccountCode,
        ClearingAccountClass expectedAccountClass,
        DateOnly expectedBusinessDate,
        ImmutableArray<ClearingStatementPosition> bookPositions,
        ImmutableArray<ClearingMarginRequirementLine> assessedRequirements)
    {
        if (statement is null || bookPositions.IsDefault || assessedRequirements.IsDefault ||
            bookPositions.Any(p => p is null) || assessedRequirements.Any(r => r is null))
            throw new MarketDataException("clearing_reconciliation_scope", "Supply a valid statement, book positions and assessed margin requirements.");
        if (statement.ClearingHouseCode != expectedClearingHouseCode ||
            statement.ClearingFirmCode != expectedClearingFirmCode ||
            statement.AccountCode != expectedAccountCode ||
            statement.AccountClass != expectedAccountClass ||
            statement.BusinessDate != expectedBusinessDate)
            throw new MarketDataException("clearing_reconciliation_scope",
                "Clearing statement clearing house, firm, account, segregation class and business date must match the reconciliation scope exactly.");
        if (bookPositions.Select(p => p.ContractKey).Distinct(StringComparer.Ordinal).Count() != bookPositions.Length)
            throw new MarketDataException("clearing_reconciliation_scope", "Book positions must have distinct contract keys.");
        if (assessedRequirements.Select(r => (r.Component, r.CurrencyCode)).Distinct().Count() != assessedRequirements.Length)
            throw new MarketDataException("clearing_reconciliation_scope", "Assessed requirements must have distinct (component, currency) pairs.");

        var stmtPosMap = statement.Positions.ToDictionary(p => p.ContractKey, StringComparer.Ordinal);
        var bookPosMap = bookPositions.ToDictionary(p => p.ContractKey, StringComparer.Ordinal);
        var allContractKeys = stmtPosMap.Keys.Union(bookPosMap.Keys, StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal);

        var posLines = ImmutableArray.CreateBuilder<PositionReconciliationLine>();
        var anyVariance = false;
        var anyIncomplete = false;

        foreach (var key in allContractKeys)
        {
            var inStmt = stmtPosMap.TryGetValue(key, out var sp);
            var inBook = bookPosMap.TryGetValue(key, out var bp);
            if (inStmt && !inBook)
            {
                anyIncomplete = true;
                posLines.Add(new(key, PositionReconciliationStatus.MissingInBook, sp!.LongLots, sp.ShortLots, null, null,
                    sp.SettlementPrice, null, sp.VariationMarginAmount, null));
            }
            else if (!inStmt && inBook)
            {
                anyIncomplete = true;
                posLines.Add(new(key, PositionReconciliationStatus.MissingInStatement, null, null, bp!.LongLots, bp.ShortLots,
                    null, bp.SettlementPrice, null, bp.VariationMarginAmount));
            }
            else
            {
                if (sp!.CurrencyCode != bp!.CurrencyCode)
                    throw new MarketDataException("clearing_reconciliation_scope", $"Currency mismatch for {key}: statement {sp.CurrencyCode} vs book {bp.CurrencyCode}.");
                var vmMissingOneSide = sp.VariationMarginAmount.HasValue != bp.VariationMarginAmount.HasValue;
                var vmMismatch = sp.VariationMarginAmount.HasValue && bp.VariationMarginAmount.HasValue &&
                    sp.VariationMarginAmount.Value != bp.VariationMarginAmount.Value;
                PositionReconciliationStatus status;
                if (sp.LongLots != bp.LongLots || sp.ShortLots != bp.ShortLots)
                    status = PositionReconciliationStatus.QuantityMismatch;
                else if (sp.SettlementPrice != bp.SettlementPrice)
                    status = PositionReconciliationStatus.PriceMismatch;
                else if (vmMismatch || vmMissingOneSide)
                    status = PositionReconciliationStatus.VariationMarginMismatch;
                else
                    status = PositionReconciliationStatus.Matched;

                if (vmMissingOneSide) anyIncomplete = true;
                else if (status != PositionReconciliationStatus.Matched) anyVariance = true;
                posLines.Add(new(key, status, sp.LongLots, sp.ShortLots, bp.LongLots, bp.ShortLots,
                    sp.SettlementPrice, bp.SettlementPrice, sp.VariationMarginAmount, bp.VariationMarginAmount));
            }
        }

        var stmtReqMap = statement.Requirements.ToDictionary(r => (r.Component, r.CurrencyCode));
        var bookReqMap = assessedRequirements.ToDictionary(r => (r.Component, r.CurrencyCode));
        var allMarginKeys = stmtReqMap.Keys.Union(bookReqMap.Keys)
            .OrderBy(k => k.Component).ThenBy(k => k.CurrencyCode, StringComparer.Ordinal);

        var marginLines = ImmutableArray.CreateBuilder<MarginReconciliationLine>();
        foreach (var key in allMarginKeys)
        {
            var inStmt = stmtReqMap.TryGetValue(key, out var sr);
            var inBook = bookReqMap.TryGetValue(key, out var br);
            if (!inStmt || !inBook)
            {
                anyIncomplete = true;
                marginLines.Add(new(key.Component, key.CurrencyCode, sr?.Amount, br?.Amount, null, Matched: false, CoverageComplete: false));
            }
            else
            {
                var variance = sr!.Amount - br!.Amount;
                var matched = variance.CompareTo(default) == 0;
                if (!matched) anyVariance = true;
                marginLines.Add(new(key.Component, key.CurrencyCode, sr.Amount, br.Amount, variance, matched, CoverageComplete: true));
            }
        }

        var overall = anyIncomplete
            ? ClearingReconciliationStatus.CoverageIncomplete
            : anyVariance
                ? ClearingReconciliationStatus.VarianceObserved
                : ClearingReconciliationStatus.Matched;

        return new(statement.StatementId, statement.RevisionNumber, statement.ClearingHouseCode,
            statement.ClearingFirmCode, statement.AccountCode, statement.AccountClass,
            statement.BusinessDate, overall, posLines.ToImmutable(), marginLines.ToImmutable());
    }
}
