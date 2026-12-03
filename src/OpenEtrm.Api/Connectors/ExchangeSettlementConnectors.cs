using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

/// <summary>
/// Shared clean-room JSON settlement-feed intake helper for exchange settlement adapters (CME, ICE, and future venues).
/// Keeps date-only settlements with null ObservedAtUtc rather than inventing midnight instants.
/// </summary>
internal static class ExchangeSettlementFeedClient
{
    public static async Task<SettlementPriceBatch> FetchAsync(
        HttpClient http,
        ExchangeApiConnectionSettings settings,
        ConnectorDescriptor descriptor,
        SettlementPriceQuery query,
        CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit settlement price query.");
        var baseUri = settings.ValidateAndParseBaseUri();
        var started = ConnectorValidation.UtcNowMicros();

        var products = string.Join(",", query.ProductCodes);
        var queryUri = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/settlements?exchange={Uri.EscapeDataString(query.ExchangeCode)}&date={query.BusinessDate:yyyy-MM-dd}&role={Uri.EscapeDataString(query.Role.ToString())}&products={Uri.EscapeDataString(products)}&limit={query.MaximumRecords}");
        using var req = new HttpRequestMessage(HttpMethod.Get, queryUri);
        req.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);

        var (bytes, sha256, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, req, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "connector_authentication", "connector_entitlement", "connector_rate_limit",
            "connector_unavailable", "connector_limit", "connector_proxy_not_permitted", ct);

        using var json = ConnectorHttpGuard.ParseStrictJson(bytes, "connector_response");
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("settlements", out var arr) || arr.ValueKind != JsonValueKind.Array)
            throw new MarketDataException("connector_response", "Settlement payload must be a JSON object with a 'settlements' array.");

        var allowedProducts = query.ProductCodes.ToHashSet(StringComparer.Ordinal);
        var prices = ImmutableArray.CreateBuilder<CapturedSettlementPrice>();
        foreach (var row in arr.EnumerateArray())
        {
            if (prices.Count >= query.MaximumRecords)
                throw new MarketDataException("connector_limit", "Settlement payload exceeded the requested record limit.");
            if (row.ValueKind != JsonValueKind.Object)
                throw new MarketDataException("connector_response", "Settlement entry must be a JSON object.");

            var exchange = ConnectorHttpGuard.RequiredString(row, "exchangeCode", "connector_response");
            var product = ConnectorHttpGuard.RequiredString(row, "productCode", "connector_response");
            if (exchange != query.ExchangeCode || !allowedProducts.Contains(product))
                throw new MarketDataException("connector_response", $"Settlement row {exchange}/{product} is outside the requested scope.");

            var contract = ConnectorHttpGuard.RequiredString(row, "contractCode", "connector_response");
            var maturity = ConnectorHttpGuard.RequiredString(row, "maturityPeriod", "connector_response");
            var kind = ParseEnum<ExecutionInstrumentKind>(ConnectorHttpGuard.RequiredString(row, "instrumentKind", "connector_response"));
            ExecutionOptionRight? right = ConnectorHttpGuard.OptionalString(row, "optionRight", "connector_response") is { } rText
                ? ParseEnum<ExecutionOptionRight>(rText) : null;
            var strike = ConnectorHttpGuard.OptionalDecimal(row, "strikePrice", "connector_response");

            if (!DateOnly.TryParseExact(ConnectorHttpGuard.RequiredString(row, "businessDate", "connector_response"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bizDate) ||
                bizDate != query.BusinessDate)
                throw new MarketDataException("connector_response", "Settlement businessDate does not match the requested date.");

            DateTimeOffset? observedAtUtc = ConnectorHttpGuard.OptionalString(row, "observedAtUtc", "connector_response") is { } obsText
                ? ConnectorValidation.ParseStrictUtc(obsText, "connector_response")
                : null;

            var role = ParseEnum<ObservationRole>(ConnectorHttpGuard.RequiredString(row, "role", "connector_response"));
            if (role != query.Role)
                throw new MarketDataException("connector_response", "Settlement observation role does not match the requested role.");

            var state = ParseEnum<PublicationState>(ConnectorHttpGuard.RequiredString(row, "publicationState", "connector_response"));
            var rev = ConnectorHttpGuard.RequiredPositiveInt(row, "revisionNumber", "connector_response");
            var price = ConnectorHttpGuard.RequiredDecimal(row, "price", "connector_response");
            var currency = ConnectorHttpGuard.RequiredString(row, "currencyCode", "connector_response");
            var unit = ConnectorHttpGuard.RequiredString(row, "quoteUnitCode", "connector_response");
            var volume = ConnectorHttpGuard.OptionalDecimal(row, "volume", "connector_response");
            var openInterest = ConnectorHttpGuard.OptionalDecimal(row, "openInterest", "connector_response");

            prices.Add(new(descriptor.ProviderCode, exchange, product, contract, maturity, kind, right, strike,
                bizDate, observedAtUtc, role, state, rev, price, currency, unit, volume, openInterest, sha256));
        }

        var completed = ConnectorValidation.UtcNowMicros();
        var doc = new ConnectorEvidenceDocument(queryUri.AbsoluteUri, receivedAt, sha256, "application/json",
            settings.AllowSyntheticLoopback ? "synthetic_loopback_http" : "http_response", bytes.Length);
        var inputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            query.RequestId, query.ExchangeCode,
            businessDate = query.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            role = query.Role.ToString(), query.ProductCodes, query.MaximumRecords
        });
        var outputSha = ConnectorValidation.CanonicalJsonSha256(prices.Select(p => new
        {
            p.IdentityKey,
            p.MaturityPeriod,
            kind = p.InstrumentKind.ToString(),
            right = p.OptionRight?.ToString(),
            strike = p.StrikePrice?.ToString(),
            observedAtUtc = p.ObservedAtUtc is { } o ? ConnectorValidation.FormatUtc(o) : null,
            publicationState = p.PublicationState.ToString(),
            price = p.Price.ToString(),
            p.CurrencyCode,
            p.QuoteUnitCode,
            volume = p.Volume?.ToString(),
            openInterest = p.OpenInterest?.ToString()
        }));
        var receipt = new ConnectorBatchReceipt(
            ConnectorBatchReceipt.IntakeSchema, descriptor.ConnectorId, descriptor.ProviderCode,
            descriptor.ProvenanceKind, query.RequestId, started, completed, inputSha, outputSha, [doc], tradingEnabled: false);

        return new(receipt, prices.ToImmutable());
    }

    private static TEnum ParseEnum<TEnum>(string text) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new MarketDataException("connector_response", $"Unsupported value '{text}' for {typeof(TEnum).Name}.");
}

public sealed class CmeSettlementPriceAdapter : IMarketSettlementConnector
{
    public const string ProtocolVersion = "cme_settlement_clean_room_v1";
    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public CmeSettlementPriceAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "cme_settlement_prices")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit CME settlement settings.");
        Descriptor = new("CME", connectorId, ProtocolVersion, [ConnectorCapability.SettlementPrices], settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room CME settlement price intake adapter. Grants no CME Group market data redistribution rights.");
    }

    public Task<SettlementPriceBatch> FetchSettlementsAsync(SettlementPriceQuery query, CancellationToken ct) =>
        ExchangeSettlementFeedClient.FetchAsync(http, settings, Descriptor, query, ct);
}

public sealed class IceSettlementPriceAdapter : IMarketSettlementConnector
{
    public const string ProtocolVersion = "ice_settlement_clean_room_v1";
    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public IceSettlementPriceAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "ice_settlement_prices")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit ICE settlement settings.");
        Descriptor = new("ICE", connectorId, ProtocolVersion, [ConnectorCapability.SettlementPrices], settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room ICE settlement price intake adapter. Grants no ICE market data redistribution rights.");
    }

    public Task<SettlementPriceBatch> FetchSettlementsAsync(SettlementPriceQuery query, CancellationToken ct) =>
        ExchangeSettlementFeedClient.FetchAsync(http, settings, Descriptor, query, ct);
}

/// <summary>
/// Wraps the existing PJM/ERCOT PowerPriceClient behind the unified IIntervalPriceConnector interface
/// so additional ISO/RTO feeds (CAISO, MISO, NYISO, ISO-NE, SPP) can share one clean domain contract.
/// </summary>
public sealed class IsoPowerIntervalConnector : IIntervalPriceConnector
{
    private readonly PowerPriceClient client;
    private readonly PowerProviderSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public IsoPowerIntervalConnector(
        HttpClient http,
        Func<Task> requestSlot,
        PowerProviderSettings settings,
        int pageSize,
        int maximumRows,
        ConnectorProvenanceKind provenanceKind = ConnectorProvenanceKind.OfficialExchangeApi)
    {
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit power provider settings.");
        if (!ConnectorValidation.IsCode(settings.Provider))
            throw new MarketDataException("connector_configuration", "Supply a valid ISO/RTO provider code.");
        if (provenanceKind is not (ConnectorProvenanceKind.OfficialExchangeApi or ConnectorProvenanceKind.SyntheticProxy))
            throw new MarketDataException("connector_configuration", "HTTP ISO interval connector supports only OfficialExchangeApi or SyntheticProxy provenance.");
        var allowLoopback = provenanceKind == ConnectorProvenanceKind.SyntheticProxy;
        ConnectorHttpGuard.ValidateEndpointUri(settings.BaseUrl, allowLoopback, "connector_configuration", requireHttpsAlways: true);
        if (!string.IsNullOrWhiteSpace(settings.TokenUrl))
            ConnectorHttpGuard.ValidateEndpointUri(settings.TokenUrl, allowLoopback, "connector_configuration", requireHttpsAlways: true);

        client = new PowerPriceClient(http, requestSlot, settings, pageSize, maximumRows);
        Descriptor = new(
            settings.Provider,
            $"iso_interval_{settings.Provider.ToLowerInvariant()}",
            "power_import_v1",
            [ConnectorCapability.IntervalPrices],
            provenanceKind,
            requiresEntitlement: provenanceKind == ConnectorProvenanceKind.OfficialExchangeApi,
            "Unified ISO/RTO interval price connector over PowerPriceClient. Grants no ISO/RTO data rights.");
    }

    public async Task<IntervalPriceBatch> FetchIntervalsAsync(IntervalPriceQuery query, CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit interval price query.");
        if (!string.Equals(query.MarketOperator, settings.Provider, StringComparison.Ordinal))
            throw new MarketDataException("connector_query", $"Connector serves {settings.Provider}, not {query.MarketOperator}.");

        var started = ConnectorValidation.UtcNowMicros();
        var rows = await client.Fetch(query.Dataset, query.Market, query.PricingPoint, query.IntervalMinutes,
            query.FromDate, query.ThroughDate, query.Clock, query.Unit, ct);
        var completed = ConnectorValidation.UtcNowMicros();

        var intervals = rows.Select(r => new CapturedIntervalPrice(r.Start, r.End, r.Price, r.Revision)).ToImmutableArray();
        var inputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            query.RequestId, query.MarketOperator, query.Dataset, query.Market, query.PricingPoint, query.IntervalMinutes,
            fromDate = query.FromDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            throughDate = query.ThroughDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        var outputSha = ConnectorValidation.CanonicalJsonSha256(intervals.Select(i => new
        {
            startUtc = ConnectorValidation.FormatUtc(i.StartUtc),
            endUtc = ConnectorValidation.FormatUtc(i.EndUtc),
            price = i.Price.Value.ToString(),
            i.Revision
        }));
        // PowerPriceClient streams pages internally without retaining raw wire bytes; keep Documents empty rather than fabricating a 0-byte document hash.
        var receipt = new ConnectorBatchReceipt(
            ConnectorBatchReceipt.IntakeSchema, Descriptor.ConnectorId, Descriptor.ProviderCode,
            Descriptor.ProvenanceKind, query.RequestId, started, completed, inputSha, outputSha, [], tradingEnabled: false);

        return new(receipt, intervals);
    }
}

internal static class SyntheticProxyQueryHelper
{
    public static Dictionary<string, string> ParseQuery(Uri? uri)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var raw = uri?.Query;
        if (string.IsNullOrEmpty(raw)) return map;
        foreach (var part in raw.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0) continue;
            map[Uri.UnescapeDataString(part[..eq])] = Uri.UnescapeDataString(part[(eq + 1)..]);
        }
        return map;
    }

    public static DateOnly ResolveDate(Dictionary<string, string> query, DateOnly fallback) =>
        query.TryGetValue("date", out var text) &&
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : fallback;

    public static bool TryNextMonth(DateOnly bizDate, out DateOnly next)
    {
        if (bizDate.Year >= 9999 && bizDate.Month == 12)
        {
            next = default;
            return false;
        }
        next = bizDate.AddMonths(1);
        return true;
    }
}

public sealed class SyntheticCmeSettlementProxyHandler : HttpMessageHandler
{
    private readonly int revisionNumber;

    public SyntheticCmeSettlementProxyHandler(int revisionNumber = 1)
    {
        if (revisionNumber is < 1 or > 2)
            throw new MarketDataException("connector_configuration", "Synthetic CME settlement proxy supports revision 1 or 2.");
        this.revisionNumber = revisionNumber;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var q = SyntheticProxyQueryHelper.ParseQuery(request.RequestUri);
        var bizDate = SyntheticProxyQueryHelper.ResolveDate(q, new DateOnly(2040, 11, 15));
        if (!SyntheticProxyQueryHelper.TryNextMonth(bizDate, out var maturity))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        var role = q.TryGetValue("role", out var r) && r is "DailySettlement" or "FinalContractSettlement" or "IndexFixing"
            ? r : "DailySettlement";
        var matPeriod = maturity.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var matCode = maturity.ToString("yyyyMM", CultureInfo.InvariantCulture);
        var dateText = bizDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var requestedProducts = q.TryGetValue("products", out var pList) && !string.IsNullOrWhiteSpace(pList)
            ? pList.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal)
            : null;

        var rows = new List<object>();
        if (requestedProducts is null || requestedProducts.Contains("SYN_NG"))
        {
            rows.Add(new
            {
                exchangeCode = "NYMEX", productCode = "SYN_NG", contractCode = $"SYN_NG_{matCode}",
                maturityPeriod = matPeriod, instrumentKind = "Future", businessDate = dateText,
                role, publicationState = "Final", revisionNumber,
                price = revisionNumber == 1 ? "3.275" : "3.295",
                currencyCode = "USD", quoteUnitCode = "MMBtu", volume = "1420", openInterest = "38000"
            });
        }
        if (requestedProducts is null || requestedProducts.Contains("SYN_CL"))
        {
            rows.Add(new
            {
                exchangeCode = "NYMEX", productCode = "SYN_CL", contractCode = $"SYN_CL_{matCode}",
                maturityPeriod = matPeriod, instrumentKind = "Future", businessDate = dateText,
                role, publicationState = "Final", revisionNumber,
                price = revisionNumber == 1 ? "71.40" : "71.85",
                currencyCode = "USD", quoteUnitCode = "bbl", volume = "9800", openInterest = "112000"
            });
        }

        var payload = JsonSerializer.Serialize(new { settlements = rows });
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}

public sealed class SyntheticIceSettlementProxyHandler : HttpMessageHandler
{
    private readonly int revisionNumber;

    public SyntheticIceSettlementProxyHandler(int revisionNumber = 1)
    {
        if (revisionNumber is < 1 or > 2)
            throw new MarketDataException("connector_configuration", "Synthetic ICE settlement proxy supports revision 1 or 2.");
        this.revisionNumber = revisionNumber;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var q = SyntheticProxyQueryHelper.ParseQuery(request.RequestUri);
        var bizDate = SyntheticProxyQueryHelper.ResolveDate(q, new DateOnly(2040, 11, 15));
        if (!SyntheticProxyQueryHelper.TryNextMonth(bizDate, out var maturity))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        var role = q.TryGetValue("role", out var r) && r is "DailySettlement" or "FinalContractSettlement" or "IndexFixing"
            ? r : "FinalContractSettlement";
        var matPeriod = maturity.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var matCode = maturity.ToString("yyyyMM", CultureInfo.InvariantCulture);
        var dateText = bizDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var requestedProducts = q.TryGetValue("products", out var pList) && !string.IsNullOrWhiteSpace(pList)
            ? pList.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal)
            : null;

        var rows = new List<object>();
        if (requestedProducts is null || requestedProducts.Contains("SYN_H"))
        {
            rows.Add(new
            {
                exchangeCode = "IFED", productCode = "SYN_H", contractCode = $"SYN_H_{matCode}",
                maturityPeriod = matPeriod, instrumentKind = "Future", businessDate = dateText,
                role, publicationState = "Final", revisionNumber,
                price = revisionNumber == 1 ? "3.185" : "3.215",
                currencyCode = "USD", quoteUnitCode = "MMBtu", volume = "610", openInterest = "14500"
            });
        }

        var payload = JsonSerializer.Serialize(new { settlements = rows });
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}
