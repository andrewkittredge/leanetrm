using System.Collections.Immutable;

namespace OpenEtrm.MarketData.Connectors;

public enum ExecutionSide { Buy = 1, Sell }
public enum ExecutionInstrumentKind { Future = 1, FuturesOption, ClearedSwap }
public enum ExecutionOptionRight { Call = 1, Put }
public enum ExecutionPositionEffect { Open = 1, Close }
public enum ExecutionStatus { New = 1, Amended, Cancelled, Bust }
public enum TradeCaptureIntakeOutcome { NewExecution = 1, IdempotentDuplicate, RevisionUpdate }

public interface IExchangeTradeCaptureConnector
{
    ConnectorDescriptor Descriptor { get; }
    Task<TradeCaptureBatch> FetchExecutionsAsync(TradeCaptureQuery query, CancellationToken ct);
}

public sealed record TradeCaptureQuery
{
    public Guid RequestId { get; }
    public string ExchangeCode { get; }
    public string AccountCode { get; }
    public DateTimeOffset FromUtc { get; }
    public DateTimeOffset ThroughUtc { get; }
    public string? Cursor { get; }
    public int MaximumRecords { get; }

    public TradeCaptureQuery(
        Guid requestId,
        string exchangeCode,
        string accountCode,
        DateTimeOffset fromUtc,
        DateTimeOffset throughUtc,
        string? cursor,
        int maximumRecords)
    {
        if (requestId == Guid.Empty || !ConnectorValidation.IsCode(exchangeCode) || !ConnectorValidation.IsCode(accountCode))
            throw Error("Supply an explicit request id, exchange code and account code.");
        if (!ConnectorValidation.IsStrictUtc(fromUtc))
            throw Error("Supply an explicit strict UTC start instant.");
        if (!ConnectorValidation.IsStrictUtc(throughUtc) || throughUtc < fromUtc ||
            (throughUtc - fromUtc) > TimeSpan.FromDays(ConnectorValidation.MaximumWindowDays))
            throw Error("Supply an explicit bounded UTC window of at most 31 days with ThroughUtc >= FromUtc.");
        if (cursor is not null && (string.IsNullOrWhiteSpace(cursor) || cursor.Length > 256))
            throw Error("Supply a bounded non-empty pagination cursor or null.");
        if (maximumRecords is < 1 or > ConnectorValidation.MaximumBatchRecords)
            throw Error("Supply an explicit positive record bound within limits.");
        RequestId = requestId;
        ExchangeCode = exchangeCode;
        AccountCode = accountCode;
        FromUtc = fromUtc;
        ThroughUtc = throughUtc;
        Cursor = cursor;
        MaximumRecords = maximumRecords;
    }

    private static MarketDataException Error(string message) => new("connector_query", message);
}

public sealed record CapturedTradeExecution
{
    public string ProviderCode { get; }
    public string ExchangeCode { get; }
    public string ClearingHouseCode { get; }
    public string ExecutionId { get; }
    public int RevisionNumber { get; }
    public string? SupersedesExecutionId { get; }
    public DateOnly TradeDate { get; }
    public DateTimeOffset ExecutedAtUtc { get; }
    public ExecutionInstrumentKind InstrumentKind { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public ExecutionOptionRight? OptionRight { get; }
    public ExactDecimal? StrikePrice { get; }
    public ExecutionSide Side { get; }
    public ExactDecimal QuantityLots { get; }
    public ExactDecimal ExecutionPrice { get; }
    public string CurrencyCode { get; }
    public string PriceUnitCode { get; }
    public ExecutionPositionEffect? PositionEffect { get; }
    public string AccountCode { get; }
    public string ClearingFirmCode { get; }
    public string? ExecutingBrokerCode { get; }
    public string? CounterpartyCode { get; }
    public ExecutionStatus Status { get; }
    public string DocumentSha256 { get; }

    public string DeterministicDeduplicationKey => ConnectorValidation.Sha256Hex(
        $"openetrm_exec_key_v1\0{ProviderCode}\0{ExchangeCode}\0{ExecutionId}\0{RevisionNumber}");

    public string EconomicPayloadSha256 => ConnectorValidation.Sha256Hex(string.Join('\0',
        "openetrm_exec_payload_v1",
        ProviderCode, ExchangeCode, ClearingHouseCode, ExecutionId, RevisionNumber.ToString(System.Globalization.CultureInfo.InvariantCulture),
        SupersedesExecutionId ?? "", TradeDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ConnectorValidation.FormatUtc(ExecutedAtUtc), InstrumentKind.ToString(), ProductCode, ContractCode, MaturityPeriod,
        OptionRight?.ToString() ?? "", StrikePrice?.ToString() ?? "", Side.ToString(), QuantityLots.ToString(),
        ExecutionPrice.ToString(), CurrencyCode, PriceUnitCode, PositionEffect?.ToString() ?? "",
        AccountCode, ClearingFirmCode, ExecutingBrokerCode ?? "", CounterpartyCode ?? "", Status.ToString()));

    public CapturedTradeExecution(
        string providerCode,
        string exchangeCode,
        string clearingHouseCode,
        string executionId,
        int revisionNumber,
        string? supersedesExecutionId,
        DateOnly tradeDate,
        DateTimeOffset executedAtUtc,
        ExecutionInstrumentKind instrumentKind,
        string productCode,
        string contractCode,
        string maturityPeriod,
        ExecutionOptionRight? optionRight,
        ExactDecimal? strikePrice,
        ExecutionSide side,
        ExactDecimal quantityLots,
        ExactDecimal executionPrice,
        string currencyCode,
        string priceUnitCode,
        ExecutionPositionEffect? positionEffect,
        string accountCode,
        string clearingFirmCode,
        string? executingBrokerCode,
        string? counterpartyCode,
        ExecutionStatus status,
        string documentSha256)
    {
        if (!ConnectorValidation.IsCode(providerCode) || !ConnectorValidation.IsCode(exchangeCode) ||
            !ConnectorValidation.IsCode(clearingHouseCode) || !ConnectorValidation.IsCode(executionId) ||
            revisionNumber < 1 ||
            (supersedesExecutionId is not null && !ConnectorValidation.IsCode(supersedesExecutionId)) ||
            !ConnectorValidation.IsSupportedDate(tradeDate) ||
            !ConnectorValidation.IsStrictUtc(executedAtUtc) ||
            !Enum.IsDefined(instrumentKind) ||
            !ConnectorValidation.IsCode(productCode) || !ConnectorValidation.IsCode(contractCode) ||
            !ConnectorValidation.IsMaturityPeriod(maturityPeriod) ||
            !Enum.IsDefined(side) || quantityLots.CompareTo(default) <= 0 ||
            !ConnectorValidation.IsIsoCurrency(currencyCode) ||
            !ConnectorValidation.IsCode(priceUnitCode) ||
            (positionEffect is not null && !Enum.IsDefined(positionEffect.Value)) ||
            !ConnectorValidation.IsCode(accountCode) || !ConnectorValidation.IsCode(clearingFirmCode) ||
            (executingBrokerCode is not null && !ConnectorValidation.IsCode(executingBrokerCode)) ||
            (counterpartyCode is not null && !ConnectorValidation.IsCode(counterpartyCode)) ||
            !Enum.IsDefined(status) || !ConnectorValidation.IsSha256(documentSha256))
            throw Error("Supply explicit venue, clearing, timing, pricing, unit, account and digest fields.");

        if (optionRight is not null && !Enum.IsDefined(optionRight.Value))
            throw Error("Select a supported option right.");
        if (instrumentKind == ExecutionInstrumentKind.FuturesOption && (optionRight is null || strikePrice is null))
            throw Error("Futures option execution requires an explicit call/put right and strike price.");
        if (instrumentKind != ExecutionInstrumentKind.FuturesOption && (optionRight is not null || strikePrice is not null))
            throw Error("Non-option execution cannot specify an option right or strike price.");

        ProviderCode = providerCode;
        ExchangeCode = exchangeCode;
        ClearingHouseCode = clearingHouseCode;
        ExecutionId = executionId;
        RevisionNumber = revisionNumber;
        SupersedesExecutionId = supersedesExecutionId;
        TradeDate = tradeDate;
        ExecutedAtUtc = executedAtUtc;
        InstrumentKind = instrumentKind;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        OptionRight = optionRight;
        StrikePrice = strikePrice;
        Side = side;
        QuantityLots = quantityLots;
        ExecutionPrice = executionPrice;
        CurrencyCode = currencyCode;
        PriceUnitCode = priceUnitCode;
        PositionEffect = positionEffect;
        AccountCode = accountCode;
        ClearingFirmCode = clearingFirmCode;
        ExecutingBrokerCode = executingBrokerCode;
        CounterpartyCode = counterpartyCode;
        Status = status;
        DocumentSha256 = documentSha256;
    }

    private static MarketDataException Error(string message) => new("connector_execution", message);
}

public sealed record TradeCaptureBatch
{
    public ConnectorBatchReceipt Receipt { get; }
    public ImmutableArray<CapturedTradeExecution> Executions { get; }
    public string? NextCursor { get; }
    public bool Complete { get; }

    public TradeCaptureBatch(
        ConnectorBatchReceipt receipt,
        ImmutableArray<CapturedTradeExecution> executions,
        string? nextCursor,
        bool complete)
    {
        if (receipt is null || executions.IsDefault || executions.Any(e => e is null))
            throw new MarketDataException("connector_batch", "Trade capture batch requires a receipt and non-null executions.");
        if (complete && nextCursor is not null)
            throw new MarketDataException("connector_batch", "A complete trade capture batch cannot declare a next cursor.");
        if (!complete && (string.IsNullOrWhiteSpace(nextCursor) || nextCursor.Length > 256))
            throw new MarketDataException("connector_batch", "An incomplete trade capture batch requires a bounded non-empty next cursor.");
        if (executions.Select(e => e.DeterministicDeduplicationKey).Distinct(StringComparer.Ordinal).Count() != executions.Length)
            throw new MarketDataException("connector_batch", "Trade capture batch contains duplicate execution revisions.");
        Receipt = receipt;
        Executions = executions;
        NextCursor = nextCursor;
        Complete = complete;
    }
}

public sealed record TradeCaptureClassification(
    CapturedTradeExecution Execution,
    TradeCaptureIntakeOutcome Outcome,
    string? MatchedDeduplicationKey);

/// <summary>
/// Enforces D238 idempotency at the execution intake boundary: exact replay is a no-op,
/// higher revisions append, and conflicting payloads at the same key/revision or regressive revisions refuse.
/// </summary>
public static class TradeCaptureReconciler
{
    public static ImmutableArray<TradeCaptureClassification> Classify(
        ImmutableArray<CapturedTradeExecution> knownExecutions,
        ImmutableArray<CapturedTradeExecution> incoming)
    {
        if (knownExecutions.IsDefault || incoming.IsDefault ||
            knownExecutions.Any(e => e is null) || incoming.Any(e => e is null))
            throw new MarketDataException("connector_execution", "Supply non-null known and incoming execution collections.");

        var byExactKey = new Dictionary<string, CapturedTradeExecution>(StringComparer.Ordinal);
        var highestRevision = new Dictionary<(string Provider, string Exchange, string ExecutionId), int>();
        foreach (var item in knownExecutions)
        {
            if (!byExactKey.TryAdd(item.DeterministicDeduplicationKey, item))
                throw new MarketDataException("connector_execution_conflict", "Known executions contain duplicate keys.");
            var identity = (item.ProviderCode, item.ExchangeCode, item.ExecutionId);
            if (!highestRevision.TryGetValue(identity, out var maxRev) || item.RevisionNumber > maxRev)
                highestRevision[identity] = item.RevisionNumber;
        }

        var results = ImmutableArray.CreateBuilder<TradeCaptureClassification>(incoming.Length);
        var seenIncoming = new Dictionary<string, CapturedTradeExecution>(StringComparer.Ordinal);
        foreach (var candidate in incoming)
        {
            if (seenIncoming.TryGetValue(candidate.DeterministicDeduplicationKey, out var priorInBatch))
            {
                if (priorInBatch.EconomicPayloadSha256 != candidate.EconomicPayloadSha256)
                    throw new MarketDataException("connector_execution_conflict", "Incoming batch contains conflicting payloads for the same execution revision.");
                results.Add(new(candidate, TradeCaptureIntakeOutcome.IdempotentDuplicate, priorInBatch.DeterministicDeduplicationKey));
                continue;
            }
            seenIncoming[candidate.DeterministicDeduplicationKey] = candidate;

            if (byExactKey.TryGetValue(candidate.DeterministicDeduplicationKey, out var matched))
            {
                if (matched.EconomicPayloadSha256 != candidate.EconomicPayloadSha256)
                    throw new MarketDataException("connector_execution_conflict",
                        $"Execution {candidate.ExecutionId} revision {candidate.RevisionNumber} conflicts with the previously recorded payload.");
                results.Add(new(candidate, TradeCaptureIntakeOutcome.IdempotentDuplicate, matched.DeterministicDeduplicationKey));
                continue;
            }

            var identity = (candidate.ProviderCode, candidate.ExchangeCode, candidate.ExecutionId);
            if (highestRevision.TryGetValue(identity, out var currentMax))
            {
                if (candidate.RevisionNumber < currentMax)
                    throw new MarketDataException("connector_execution_conflict",
                        $"Execution {candidate.ExecutionId} revision {candidate.RevisionNumber} precedes recorded revision {currentMax}.");
                highestRevision[identity] = candidate.RevisionNumber;
                results.Add(new(candidate, TradeCaptureIntakeOutcome.RevisionUpdate, null));
            }
            else
            {
                highestRevision[identity] = candidate.RevisionNumber;
                results.Add(new(candidate, TradeCaptureIntakeOutcome.NewExecution, null));
            }
        }
        return results.ToImmutable();
    }
}
