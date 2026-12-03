using System.Collections.Immutable;
using OpenEtrm.MarketData.Power;

namespace OpenEtrm.MarketData.Connectors;

public interface IMarketSettlementConnector
{
    ConnectorDescriptor Descriptor { get; }
    Task<SettlementPriceBatch> FetchSettlementsAsync(SettlementPriceQuery query, CancellationToken ct);
}

public interface IIntervalPriceConnector
{
    ConnectorDescriptor Descriptor { get; }
    Task<IntervalPriceBatch> FetchIntervalsAsync(IntervalPriceQuery query, CancellationToken ct);
}

public interface IReferenceDataConnector
{
    ConnectorDescriptor Descriptor { get; }
    Task<ReferenceCaptureResult> CaptureAsync(ReferenceCaptureRequest request, CancellationToken ct);
}

public sealed record SettlementPriceQuery
{
    public Guid RequestId { get; }
    public string ExchangeCode { get; }
    public DateOnly BusinessDate { get; }
    public ObservationRole Role { get; }
    public ImmutableArray<string> ProductCodes { get; }
    public int MaximumRecords { get; }

    public SettlementPriceQuery(
        Guid requestId,
        string exchangeCode,
        DateOnly businessDate,
        ObservationRole role,
        ImmutableArray<string> productCodes,
        int maximumRecords)
    {
        if (requestId == Guid.Empty || !ConnectorValidation.IsCode(exchangeCode) ||
            !ConnectorValidation.IsSupportedDate(businessDate) ||
            role is not (ObservationRole.DailySettlement or ObservationRole.FinalContractSettlement or ObservationRole.IndexFixing) ||
            productCodes.IsDefaultOrEmpty || productCodes.Length > 256 ||
            productCodes.Any(p => !ConnectorValidation.IsCode(p)) ||
            productCodes.Distinct(StringComparer.Ordinal).Count() != productCodes.Length ||
            maximumRecords is < 1 or > ConnectorValidation.MaximumBatchRecords)
            throw new MarketDataException("connector_query", "Supply an explicit request id, exchange, date, settlement role, distinct product codes and record bound.");
        RequestId = requestId;
        ExchangeCode = exchangeCode;
        BusinessDate = businessDate;
        Role = role;
        ProductCodes = productCodes;
        MaximumRecords = maximumRecords;
    }
}

public sealed record CapturedSettlementPrice
{
    public string ProviderCode { get; }
    public string ExchangeCode { get; }
    public string ProductCode { get; }
    public string ContractCode { get; }
    public string MaturityPeriod { get; }
    public ExecutionInstrumentKind InstrumentKind { get; }
    public ExecutionOptionRight? OptionRight { get; }
    public ExactDecimal? StrikePrice { get; }
    public DateOnly BusinessDate { get; }
    /// <summary>Null when the source reports only a business date; never invent a midnight UTC instant.</summary>
    public DateTimeOffset? ObservedAtUtc { get; }
    public ObservationRole Role { get; }
    public PublicationState PublicationState { get; }
    public int RevisionNumber { get; }
    public ExactDecimal Price { get; }
    public string CurrencyCode { get; }
    public string QuoteUnitCode { get; }
    public ExactDecimal? Volume { get; }
    public ExactDecimal? OpenInterest { get; }
    public string DocumentSha256 { get; }

    public string IdentityKey =>
        $"{ProviderCode}|{ExchangeCode}|{ProductCode}|{ContractCode}|{MaturityPeriod}|{InstrumentKind}|{OptionRight?.ToString() ?? ""}|{StrikePrice?.ToString() ?? ""}|{BusinessDate:yyyy-MM-dd}|{Role}|{RevisionNumber}";

    public CapturedSettlementPrice(
        string providerCode,
        string exchangeCode,
        string productCode,
        string contractCode,
        string maturityPeriod,
        ExecutionInstrumentKind instrumentKind,
        ExecutionOptionRight? optionRight,
        ExactDecimal? strikePrice,
        DateOnly businessDate,
        DateTimeOffset? observedAtUtc,
        ObservationRole role,
        PublicationState publicationState,
        int revisionNumber,
        ExactDecimal price,
        string currencyCode,
        string quoteUnitCode,
        ExactDecimal? volume,
        ExactDecimal? openInterest,
        string documentSha256)
    {
        if (!ConnectorValidation.IsCode(providerCode) || !ConnectorValidation.IsCode(exchangeCode) ||
            !ConnectorValidation.IsCode(productCode) || !ConnectorValidation.IsCode(contractCode) ||
            !ConnectorValidation.IsMaturityPeriod(maturityPeriod) ||
            !Enum.IsDefined(instrumentKind) ||
            !ConnectorValidation.IsSupportedDate(businessDate) ||
            (observedAtUtc is not null && !ConnectorValidation.IsStrictUtc(observedAtUtc.Value)) ||
            role is not (ObservationRole.DailySettlement or ObservationRole.FinalContractSettlement or ObservationRole.IndexFixing) ||
            !Enum.IsDefined(publicationState) || revisionNumber < 1 ||
            !ConnectorValidation.IsIsoCurrency(currencyCode) || !ConnectorValidation.IsCode(quoteUnitCode) ||
            (volume is not null && volume.Value.CompareTo(default) < 0) ||
            (openInterest is not null && openInterest.Value.CompareTo(default) < 0) ||
            !ConnectorValidation.IsSha256(documentSha256))
            throw Error("Supply explicit venue, contract, business date, role, publication state, currency, unit and digest fields.");

        if (optionRight is not null && !Enum.IsDefined(optionRight.Value))
            throw Error("Select a supported option right.");
        if (instrumentKind == ExecutionInstrumentKind.FuturesOption && (optionRight is null || strikePrice is null))
            throw Error("Option settlement requires an explicit call/put right and strike price.");
        if (instrumentKind != ExecutionInstrumentKind.FuturesOption && (optionRight is not null || strikePrice is not null))
            throw Error("Non-option settlement cannot specify an option right or strike price.");

        ProviderCode = providerCode;
        ExchangeCode = exchangeCode;
        ProductCode = productCode;
        ContractCode = contractCode;
        MaturityPeriod = maturityPeriod;
        InstrumentKind = instrumentKind;
        OptionRight = optionRight;
        StrikePrice = strikePrice;
        BusinessDate = businessDate;
        ObservedAtUtc = observedAtUtc;
        Role = role;
        PublicationState = publicationState;
        RevisionNumber = revisionNumber;
        Price = price;
        CurrencyCode = currencyCode;
        QuoteUnitCode = quoteUnitCode;
        Volume = volume;
        OpenInterest = openInterest;
        DocumentSha256 = documentSha256;
    }

    private static MarketDataException Error(string message) => new("connector_settlement", message);
}

public sealed record SettlementPriceBatch
{
    public ConnectorBatchReceipt Receipt { get; }
    public ImmutableArray<CapturedSettlementPrice> Prices { get; }

    public SettlementPriceBatch(ConnectorBatchReceipt receipt, ImmutableArray<CapturedSettlementPrice> prices)
    {
        if (receipt is null || prices.IsDefault || prices.Any(p => p is null))
            throw new MarketDataException("connector_batch", "Settlement batch requires a receipt and non-null prices.");
        if (prices.Select(p => p.IdentityKey).Distinct(StringComparer.Ordinal).Count() != prices.Length)
            throw new MarketDataException("connector_batch", "Settlement batch contains duplicate contract settlement identities.");
        Receipt = receipt;
        Prices = prices;
    }
}

public sealed record IntervalPriceQuery
{
    public Guid RequestId { get; }
    public string MarketOperator { get; }
    public string Dataset { get; }
    public string Market { get; }
    public string PricingPoint { get; }
    public int IntervalMinutes { get; }
    public DateOnly FromDate { get; }
    public DateOnly ThroughDate { get; }
    public PowerClock Clock { get; }
    public PriceUnit Unit { get; }

    public IntervalPriceQuery(
        Guid requestId,
        string marketOperator,
        string dataset,
        string market,
        string pricingPoint,
        int intervalMinutes,
        DateOnly fromDate,
        DateOnly throughDate,
        PowerClock clock,
        PriceUnit unit)
    {
        if (requestId == Guid.Empty || !ConnectorValidation.IsCode(marketOperator) ||
            !ConnectorValidation.IsCode(dataset) || market is not ("DA" or "RT") ||
            !ConnectorValidation.IsCode(pricingPoint) ||
            intervalMinutes is not (5 or 15 or 30 or 60) ||
            !ConnectorValidation.IsSupportedDate(fromDate) ||
            !ConnectorValidation.IsSupportedDate(throughDate) ||
            throughDate < fromDate ||
            throughDate.DayNumber - fromDate.DayNumber >= ConnectorValidation.MaximumWindowDays ||
            clock is null || unit is null)
            throw Error("Supply explicit market operator, dataset, DA/RT market, pricing point, supported interval length, bounded 1-31 day window, clock and price unit.");
        RequestId = requestId;
        MarketOperator = marketOperator;
        Dataset = dataset;
        Market = market;
        PricingPoint = pricingPoint;
        IntervalMinutes = intervalMinutes;
        FromDate = fromDate;
        ThroughDate = throughDate;
        Clock = clock;
        Unit = unit;
    }

    private static MarketDataException Error(string message) => new("connector_query", message);
}

public sealed record CapturedIntervalPrice
{
    public DateTimeOffset StartUtc { get; }
    public DateTimeOffset EndUtc { get; }
    public UnitPrice Price { get; }
    public int? Revision { get; }

    public CapturedIntervalPrice(DateTimeOffset startUtc, DateTimeOffset endUtc, UnitPrice price, int? revision)
    {
        if (!ConnectorValidation.IsStrictUtc(startUtc) || !ConnectorValidation.IsStrictUtc(endUtc) ||
            endUtc <= startUtc || price is null || (revision is not null && revision < 1))
            throw new MarketDataException("connector_interval", "Captured interval price requires strict UTC bounds, typed unit price and positive revision when supplied.");
        StartUtc = startUtc;
        EndUtc = endUtc;
        Price = price;
        Revision = revision;
    }
}

public sealed record IntervalPriceBatch
{
    public ConnectorBatchReceipt Receipt { get; }
    public ImmutableArray<CapturedIntervalPrice> Intervals { get; }

    public IntervalPriceBatch(ConnectorBatchReceipt receipt, ImmutableArray<CapturedIntervalPrice> intervals)
    {
        if (receipt is null || intervals.IsDefault || intervals.Any(i => i is null))
            throw new MarketDataException("connector_batch", "Interval price batch requires a receipt and non-null intervals.");
        var ordered = intervals.OrderBy(i => i.StartUtc).ToArray();
        for (var i = 1; i < ordered.Length; i++)
        {
            if (ordered[i - 1].StartUtc == ordered[i].StartUtc)
                throw new MarketDataException("connector_batch", "Interval price batch contains duplicate UTC interval starts.");
            if (ordered[i - 1].EndUtc > ordered[i].StartUtc)
                throw new MarketDataException("connector_batch", "Interval price batch contains overlapping UTC intervals.");
        }
        Receipt = receipt;
        Intervals = intervals;
    }
}

public sealed record ReferenceProductTarget(string ExchangeCode, string ProductId);

public sealed record ReferenceCaptureRequest
{
    public Guid RequestId { get; }
    public string Kind { get; }
    public ImmutableArray<ReferenceProductTarget> Products { get; }

    public ReferenceCaptureRequest(Guid requestId, string kind, ImmutableArray<ReferenceProductTarget> products)
    {
        if (requestId == Guid.Empty || kind is not ("products" or "instruments" or "website_downloads") ||
            products.IsDefault || products.Any(p => p is null || !ConnectorValidation.IsCode(p.ExchangeCode) || !ConnectorValidation.IsCode(p.ProductId)))
            throw new MarketDataException("connector_query", "Supply an explicit request id, reference capture kind and valid product targets.");
        if (kind == "instruments" && products.IsEmpty)
            throw new MarketDataException("connector_query", "Instrument reference capture requires explicit product targets.");
        RequestId = requestId;
        Kind = kind;
        Products = products;
    }
}

public sealed record ReferenceCapturedItem(
    string ProviderCode,
    string ExchangeCode,
    string ProductId,
    string? InstrumentId,
    string DocumentSha256,
    string RawPayloadJson);

public sealed record ReferenceCaptureResult
{
    public ConnectorBatchReceipt Receipt { get; }
    public string Kind { get; }
    public string State { get; }
    public bool PointInTimeSnapshot { get; }
    public ImmutableArray<ReferenceCapturedItem> Items { get; }

    public ReferenceCaptureResult(
        ConnectorBatchReceipt receipt,
        string kind,
        string state,
        bool pointInTimeSnapshot,
        ImmutableArray<ReferenceCapturedItem> items)
    {
        if (receipt is null || string.IsNullOrWhiteSpace(kind) || state != "unqualified" || pointInTimeSnapshot ||
            items.IsDefault || items.Any(i => i is null || !ConnectorValidation.IsSha256(i.DocumentSha256)))
            throw new MarketDataException("connector_batch", "Reference capture results must remain unqualified and non-point-in-time.");
        Receipt = receipt;
        Kind = kind;
        State = state;
        PointInTimeSnapshot = pointInTimeSnapshot;
        Items = items;
    }
}
