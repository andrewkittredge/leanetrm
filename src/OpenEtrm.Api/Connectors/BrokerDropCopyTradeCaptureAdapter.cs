using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

/// <summary>
/// Clean-room generic broker/FCM/exchange JSON trade-capture connector (openetrm_trade_capture_v1).
/// Allows straightforward onboarding of additional exchanges, clearing brokers and OTC drop-copy bridges.
/// </summary>
public sealed class BrokerDropCopyTradeCaptureAdapter : IExchangeTradeCaptureConnector
{
    public const string ProtocolVersion = "openetrm_trade_capture_v1";

    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public BrokerDropCopyTradeCaptureAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string providerCode, string? connectorId = null)
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit broker drop-copy settings.");
        if (!ConnectorValidation.IsCode(providerCode))
            throw new MarketDataException("connector_configuration", "Supply a valid broker/FCM provider code.");
        Descriptor = new(
            providerCode,
            connectorId ?? $"broker_drop_copy_{providerCode.ToLowerInvariant()}",
            ProtocolVersion,
            [ConnectorCapability.TradeCapture],
            settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room generic broker/FCM JSON trade-capture connector; grants no external venue or broker access.");
    }

    public async Task<TradeCaptureBatch> FetchExecutionsAsync(TradeCaptureQuery query, CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit trade capture query.");
        var baseUri = settings.ValidateAndParseBaseUri();
        var started = ConnectorValidation.UtcNowMicros();

        var queryUri = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/executions?exchange={Uri.EscapeDataString(query.ExchangeCode)}&account={Uri.EscapeDataString(query.AccountCode)}&from={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.FromUtc))}&through={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.ThroughUtc))}&limit={query.MaximumRecords}" +
            (query.Cursor is null ? "" : $"&cursor={Uri.EscapeDataString(query.Cursor)}"));
        using var req = new HttpRequestMessage(HttpMethod.Get, queryUri);
        req.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);

        var (bytes, sha256, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, req, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "connector_authentication", "connector_entitlement", "connector_rate_limit",
            "connector_unavailable", "connector_limit", "connector_proxy_not_permitted", ct);

        using var json = ConnectorHttpGuard.ParseStrictJson(bytes, "connector_response");
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new MarketDataException("connector_response", "Broker drop-copy payload must be a JSON object.");

        var complete = root.TryGetProperty("complete", out var compEl) && compEl.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? compEl.GetBoolean()
            : throw new MarketDataException("connector_response", "Broker drop-copy payload requires boolean 'complete'.");
        var nextCursor = ConnectorHttpGuard.OptionalString(root, "nextCursor", "connector_response");

        if (!root.TryGetProperty("executions", out var arr) || arr.ValueKind != JsonValueKind.Array)
            throw new MarketDataException("connector_response", "Broker drop-copy payload requires 'executions' array.");

        var executions = ImmutableArray.CreateBuilder<CapturedTradeExecution>();
        foreach (var item in arr.EnumerateArray())
        {
            if (executions.Count >= query.MaximumRecords)
                throw new MarketDataException("connector_limit", "Broker drop-copy payload exceeded requested record bound.");
            if (item.ValueKind != JsonValueKind.Object)
                throw new MarketDataException("connector_response", "Execution entry must be a JSON object.");

            var execId = ConnectorHttpGuard.RequiredString(item, "executionId", "connector_response");
            var rev = ConnectorHttpGuard.RequiredPositiveInt(item, "revisionNumber", "connector_response");
            var supersedes = ConnectorHttpGuard.OptionalString(item, "supersedesExecutionId", "connector_response");
            if (!DateOnly.TryParseExact(ConnectorHttpGuard.RequiredString(item, "tradeDate", "connector_response"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tradeDate))
                throw new MarketDataException("connector_response", "Invalid tradeDate.");
            var executedAtUtc = ConnectorValidation.ParseStrictUtc(
                ConnectorHttpGuard.RequiredString(item, "executedAtUtc", "connector_response"), "connector_response");

            var kind = ParseEnum<ExecutionInstrumentKind>(ConnectorHttpGuard.RequiredString(item, "instrumentKind", "connector_response"));
            var side = ParseEnum<ExecutionSide>(ConnectorHttpGuard.RequiredString(item, "side", "connector_response"));
            var status = ParseEnum<ExecutionStatus>(ConnectorHttpGuard.RequiredString(item, "status", "connector_response"));
            ExecutionOptionRight? right = ConnectorHttpGuard.OptionalString(item, "optionRight", "connector_response") is { } rs
                ? ParseEnum<ExecutionOptionRight>(rs) : null;
            ExecutionPositionEffect? posEffect = ConnectorHttpGuard.OptionalString(item, "positionEffect", "connector_response") is { } ps
                ? ParseEnum<ExecutionPositionEffect>(ps) : null;

            var exec = new CapturedTradeExecution(
                Descriptor.ProviderCode,
                ConnectorHttpGuard.RequiredString(item, "exchangeCode", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "clearingHouseCode", "connector_response"),
                execId, rev, supersedes, tradeDate, executedAtUtc, kind,
                ConnectorHttpGuard.RequiredString(item, "productCode", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "contractCode", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "maturityPeriod", "connector_response"),
                right,
                ConnectorHttpGuard.OptionalDecimal(item, "strikePrice", "connector_response"),
                side,
                ConnectorHttpGuard.RequiredDecimal(item, "quantityLots", "connector_response"),
                ConnectorHttpGuard.RequiredDecimal(item, "executionPrice", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "currencyCode", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "priceUnitCode", "connector_response"),
                posEffect,
                ConnectorHttpGuard.RequiredString(item, "accountCode", "connector_response"),
                ConnectorHttpGuard.RequiredString(item, "clearingFirmCode", "connector_response"),
                ConnectorHttpGuard.OptionalString(item, "executingBrokerCode", "connector_response"),
                ConnectorHttpGuard.OptionalString(item, "counterpartyCode", "connector_response"),
                status, sha256);
            if (exec.ExchangeCode != query.ExchangeCode || exec.AccountCode != query.AccountCode ||
                exec.ExecutedAtUtc < query.FromUtc || exec.ExecutedAtUtc > query.ThroughUtc)
                throw new MarketDataException("connector_response", "Broker drop-copy execution lies outside the requested exchange, account or UTC window.");
            executions.Add(exec);
        }

        var completed = ConnectorValidation.UtcNowMicros();
        var doc = new ConnectorEvidenceDocument(queryUri.AbsoluteUri, receivedAt, sha256, "application/json",
            settings.AllowSyntheticLoopback ? "synthetic_loopback_http" : "http_response", bytes.Length);
        var inputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            query.RequestId, query.ExchangeCode, query.AccountCode,
            fromUtc = ConnectorValidation.FormatUtc(query.FromUtc),
            throughUtc = ConnectorValidation.FormatUtc(query.ThroughUtc),
            query.Cursor, query.MaximumRecords
        });
        var outputSha = ConnectorValidation.CanonicalJsonSha256(executions.Select(e => e.EconomicPayloadSha256));
        var receipt = new ConnectorBatchReceipt(
            ConnectorBatchReceipt.IntakeSchema, Descriptor.ConnectorId, Descriptor.ProviderCode,
            Descriptor.ProvenanceKind, query.RequestId, started, completed, inputSha, outputSha, [doc], tradingEnabled: false);

        return new(receipt, executions.ToImmutable(), nextCursor, complete);
    }

    private static TEnum ParseEnum<TEnum>(string text) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new MarketDataException("connector_response", $"Unsupported value '{text}' for {typeof(TEnum).Name}.");
}

public sealed class SyntheticBrokerDropCopyProxyHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var payload = JsonSerializer.Serialize(new
        {
            complete = true,
            executions = new[]
            {
                new
                {
                    executionId = "BRK-SYNTH-9001",
                    revisionNumber = 1,
                    tradeDate = "2040-11-15",
                    executedAtUtc = "2040-11-15T16:00:00Z",
                    exchangeCode = "SYNTH_EEX",
                    clearingHouseCode = "SYNTH_ECC",
                    instrumentKind = "Future",
                    productCode = "SYN_DE_BASE",
                    contractCode = "SYN_DE_BASE_204012",
                    maturityPeriod = "2040-12",
                    side = "Buy",
                    quantityLots = "2",
                    executionPrice = "74.50",
                    currencyCode = "EUR",
                    priceUnitCode = "MWh",
                    positionEffect = "Open",
                    accountCode = "ACCT-EU-01",
                    clearingFirmCode = "FCM-09",
                    executingBrokerCode = "BRK-EU-01",
                    status = "New"
                }
            }
        });

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}
