using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

internal static class ClearingStatementFeedClient
{
    public static async Task<ClearingStatementBatch> FetchAsync(
        HttpClient http,
        ExchangeApiConnectionSettings settings,
        ConnectorDescriptor descriptor,
        ClearingStatementQuery query,
        CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit clearing statement query.");
        var baseUri = settings.ValidateAndParseBaseUri();
        var started = ConnectorValidation.UtcNowMicros();

        var queryUri = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/statements?clearingHouse={Uri.EscapeDataString(query.ClearingHouseCode)}&clearingFirm={Uri.EscapeDataString(query.ClearingFirmCode)}&account={Uri.EscapeDataString(query.AccountCode)}&date={query.BusinessDate:yyyy-MM-dd}&limit={query.MaximumStatements}");
        using var req = new HttpRequestMessage(HttpMethod.Get, queryUri);
        req.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);

        var (bytes, sha256, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, req, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "connector_authentication", "connector_entitlement", "connector_rate_limit",
            "connector_unavailable", "connector_limit", "connector_proxy_not_permitted", ct);

        using var json = ConnectorHttpGuard.ParseStrictJson(bytes, "connector_response");
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("statements", out var arr) || arr.ValueKind != JsonValueKind.Array)
            throw new MarketDataException("connector_response", "Clearing statement payload requires a 'statements' array.");

        var statements = ImmutableArray.CreateBuilder<ExternalClearingStatement>();
        foreach (var item in arr.EnumerateArray())
        {
            if (statements.Count >= query.MaximumStatements)
                throw new MarketDataException("connector_limit", "Clearing statement payload exceeded requested statement limit.");
            if (item.ValueKind != JsonValueKind.Object)
                throw new MarketDataException("connector_response", "Clearing statement item must be a JSON object.");

            var stmtId = ConnectorHttpGuard.RequiredString(item, "statementId", "connector_response");
            var rev = ConnectorHttpGuard.RequiredPositiveInt(item, "revisionNumber", "connector_response");
            var pred = ConnectorHttpGuard.OptionalString(item, "predecessorStatementId", "connector_response");
            var ch = ConnectorHttpGuard.RequiredString(item, "clearingHouseCode", "connector_response");
            var firm = ConnectorHttpGuard.RequiredString(item, "clearingFirmCode", "connector_response");
            var acct = ConnectorHttpGuard.RequiredString(item, "accountCode", "connector_response");
            if (ch != query.ClearingHouseCode || firm != query.ClearingFirmCode || acct != query.AccountCode)
                throw new MarketDataException("connector_response", "Clearing statement scope disagrees with requested clearing house, firm or account.");

            var acctClass = ParseEnum<ClearingAccountClass>(ConnectorHttpGuard.RequiredString(item, "accountClass", "connector_response"));
            if (!DateOnly.TryParseExact(ConnectorHttpGuard.RequiredString(item, "businessDate", "connector_response"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var bizDate) ||
                bizDate != query.BusinessDate)
                throw new MarketDataException("connector_response", "Clearing statement businessDate disagrees with requested date.");
            var asOfUtc = ConnectorValidation.ParseStrictUtc(
                ConnectorHttpGuard.RequiredString(item, "asOfUtc", "connector_response"), "connector_response");
            var sourceVer = ConnectorHttpGuard.RequiredString(item, "sourceVersion", "connector_response");

            var positions = ImmutableArray.CreateBuilder<ClearingStatementPosition>();
            if (!item.TryGetProperty("positions", out var posArr) || posArr.ValueKind != JsonValueKind.Array)
                throw new MarketDataException("connector_response", "Clearing statement requires 'positions' array.");
            foreach (var p in posArr.EnumerateArray())
            {
                if (p.ValueKind != JsonValueKind.Object)
                    throw new MarketDataException("connector_response", "Clearing statement position entry must be a JSON object.");
                var kind = ParseEnum<ExecutionInstrumentKind>(ConnectorHttpGuard.RequiredString(p, "instrumentKind", "connector_response"));
                ExecutionOptionRight? right = ConnectorHttpGuard.OptionalString(p, "optionRight", "connector_response") is { } rt
                    ? ParseEnum<ExecutionOptionRight>(rt) : null;
                positions.Add(new(
                    ConnectorHttpGuard.RequiredString(p, "exchangeCode", "connector_response"),
                    ConnectorHttpGuard.RequiredString(p, "productCode", "connector_response"),
                    ConnectorHttpGuard.RequiredString(p, "contractCode", "connector_response"),
                    ConnectorHttpGuard.RequiredString(p, "maturityPeriod", "connector_response"),
                    kind, right, ConnectorHttpGuard.OptionalDecimal(p, "strikePrice", "connector_response"),
                    ConnectorHttpGuard.RequiredDecimal(p, "longLots", "connector_response"),
                    ConnectorHttpGuard.RequiredDecimal(p, "shortLots", "connector_response"),
                    ConnectorHttpGuard.RequiredDecimal(p, "settlementPrice", "connector_response"),
                    ConnectorHttpGuard.RequiredString(p, "currencyCode", "connector_response"),
                    ConnectorHttpGuard.OptionalDecimal(p, "variationMarginAmount", "connector_response")));
            }

            var requirements = ImmutableArray.CreateBuilder<ClearingMarginRequirementLine>();
            if (!item.TryGetProperty("requirements", out var reqArr) || reqArr.ValueKind != JsonValueKind.Array)
                throw new MarketDataException("connector_response", "Clearing statement requires 'requirements' array.");
            foreach (var m in reqArr.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object)
                    throw new MarketDataException("connector_response", "Clearing statement requirement entry must be a JSON object.");
                requirements.Add(new(
                    ParseEnum<ClearingMarginComponent>(ConnectorHttpGuard.RequiredString(m, "component", "connector_response")),
                    ConnectorHttpGuard.RequiredString(m, "currencyCode", "connector_response"),
                    ConnectorHttpGuard.RequiredDecimal(m, "amount", "connector_response"),
                    ConnectorHttpGuard.RequiredString(m, "methodCode", "connector_response"),
                    ConnectorHttpGuard.OptionalString(m, "programCode", "connector_response")));
            }

            statements.Add(new(stmtId, rev, pred, ch, firm, acct, acctClass, bizDate, asOfUtc, sourceVer, sha256,
                positions.ToImmutable(), requirements.ToImmutable()));
        }

        var completed = ConnectorValidation.UtcNowMicros();
        var doc = new ConnectorEvidenceDocument(queryUri.AbsoluteUri, receivedAt, sha256, "application/json",
            settings.AllowSyntheticLoopback ? "synthetic_loopback_http" : "http_response", bytes.Length);
        var inputSha = ConnectorValidation.CanonicalJsonSha256(new
        {
            query.RequestId, query.ClearingHouseCode, query.ClearingFirmCode, query.AccountCode,
            businessDate = query.BusinessDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            query.MaximumStatements
        });
        var outputSha = ConnectorValidation.CanonicalJsonSha256(statements.Select(s => new { s.StatementId, s.RevisionNumber, s.DocumentSha256 }));
        var receipt = new ConnectorBatchReceipt(
            ConnectorBatchReceipt.IntakeSchema, descriptor.ConnectorId, descriptor.ProviderCode,
            descriptor.ProvenanceKind, query.RequestId, started, completed, inputSha, outputSha, [doc], tradingEnabled: false);

        return new(receipt, statements.ToImmutable());
    }

    private static TEnum ParseEnum<TEnum>(string text) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(text, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new MarketDataException("connector_response", $"Unsupported value '{text}' for {typeof(TEnum).Name}.");
}

public sealed class CmeClearingStatementAdapter : IClearingStatementConnector
{
    public const string ProtocolVersion = "cme_clearing_stmt_clean_room_v1";
    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public CmeClearingStatementAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "cme_clearing_statements")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit CME clearing statement settings.");
        Descriptor = new("CME", connectorId, ProtocolVersion, [ConnectorCapability.ClearingStatements], settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room CME Clearing / FCM EOD statement adapter. Grants no CME Clearing or FCM access.");
    }

    public Task<ClearingStatementBatch> FetchStatementsAsync(ClearingStatementQuery query, CancellationToken ct) =>
        ClearingStatementFeedClient.FetchAsync(http, settings, Descriptor, query, ct);
}

public sealed class IceClearingStatementAdapter : IClearingStatementConnector
{
    public const string ProtocolVersion = "ice_clearing_stmt_clean_room_v1";
    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public IceClearingStatementAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "ice_clearing_statements")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit ICE clearing statement settings.");
        Descriptor = new("ICE", connectorId, ProtocolVersion, [ConnectorCapability.ClearingStatements], settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room ICE Clear / FCM EOD statement adapter. Grants no ICE Clear or FCM access.");
    }

    public Task<ClearingStatementBatch> FetchStatementsAsync(ClearingStatementQuery query, CancellationToken ct) =>
        ClearingStatementFeedClient.FetchAsync(http, settings, Descriptor, query, ct);
}

public sealed class SyntheticCmeClearingStatementProxyHandler : HttpMessageHandler
{
    private readonly int revisionNumber;

    public SyntheticCmeClearingStatementProxyHandler(int revisionNumber = 1)
    {
        if (revisionNumber is < 1 or > 2)
            throw new MarketDataException("connector_configuration", "Synthetic CME clearing statement proxy supports revision 1 or 2.");
        this.revisionNumber = revisionNumber;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var q = SyntheticProxyQueryHelper.ParseQuery(request.RequestUri);
        var bizDate = SyntheticProxyQueryHelper.ResolveDate(q, new DateOnly(2040, 11, 15));
        if (!SyntheticProxyQueryHelper.TryNextMonth(bizDate, out var next))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        var dateText = bizDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dateCompact = bizDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var firm = q.TryGetValue("clearingFirm", out var f) && ConnectorValidation.IsCode(f) ? f : "FCM-01";
        var acct = q.TryGetValue("account", out var a) && ConnectorValidation.IsCode(a) ? a : "ACCT-01";
        var front = bizDate;
        var stmtId = $"CME-STMT-{dateCompact}-01";

        var payload = JsonSerializer.Serialize(new
        {
            statements = new[]
            {
                new
                {
                    statementId = stmtId,
                    revisionNumber,
                    predecessorStatementId = revisionNumber == 2 ? stmtId : (string?)null,
                    clearingHouseCode = "CME_CLEARING",
                    clearingFirmCode = firm,
                    accountCode = acct,
                    accountClass = "CustomerSegregated",
                    businessDate = dateText,
                    asOfUtc = $"{dateText}T22:00:00Z",
                    sourceVersion = "cme_clear_synth_1.0",
                    positions = new[]
                    {
                        new { exchangeCode = "NYMEX", productCode = "SYN_NG", contractCode = $"SYN_NG_{front:yyyyMM}", maturityPeriod = $"{front:yyyy-MM}", instrumentKind = "Future", longLots = "10", shortLots = "0", settlementPrice = revisionNumber == 1 ? "3.275" : "3.295", currencyCode = "USD", variationMarginAmount = revisionNumber == 1 ? "2500.00" : "2700.00" },
                        new { exchangeCode = "NYMEX", productCode = "SYN_NG", contractCode = $"SYN_NG_{next:yyyyMM}", maturityPeriod = $"{next:yyyy-MM}", instrumentKind = "Future", longLots = "0", shortLots = "6", settlementPrice = revisionNumber == 1 ? "3.400" : "3.420", currencyCode = "USD", variationMarginAmount = revisionNumber == 1 ? "-900.00" : "-1020.00" }
                    },
                    requirements = new[]
                    {
                        new { component = "InitialMargin", currencyCode = "USD", amount = "27071.00", methodCode = "cme_span2_api_v1", programCode = "ENERGY_SPAN2" },
                        new { component = "MaintenanceMargin", currencyCode = "USD", amount = "24610.00", methodCode = "cme_span2_api_v1", programCode = "ENERGY_SPAN2" },
                        new { component = "VariationMargin", currencyCode = "USD", amount = revisionNumber == 1 ? "1600.00" : "1680.00", methodCode = "cme_vm", programCode = "ENERGY_SPAN2" }
                    }
                }
            }
        });
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}

public sealed class SyntheticIceClearingStatementProxyHandler : HttpMessageHandler
{
    private readonly int revisionNumber;

    public SyntheticIceClearingStatementProxyHandler(int revisionNumber = 1)
    {
        if (revisionNumber is < 1 or > 2)
            throw new MarketDataException("connector_configuration", "Synthetic ICE clearing statement proxy supports revision 1 or 2.");
        this.revisionNumber = revisionNumber;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var q = SyntheticProxyQueryHelper.ParseQuery(request.RequestUri);
        var bizDate = SyntheticProxyQueryHelper.ResolveDate(q, new DateOnly(2040, 11, 15));
        if (!SyntheticProxyQueryHelper.TryNextMonth(bizDate, out var next))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        var dateText = bizDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var dateCompact = bizDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var firm = q.TryGetValue("clearingFirm", out var f) && ConnectorValidation.IsCode(f) ? f : "FCM-02";
        var acct = q.TryGetValue("account", out var a) && ConnectorValidation.IsCode(a) ? a : "ACCT-ICE-01";
        var front = bizDate;
        var stmtId = $"ICE-STMT-{dateCompact}-01";

        var payload = JsonSerializer.Serialize(new
        {
            statements = new[]
            {
                new
                {
                    statementId = stmtId,
                    revisionNumber,
                    predecessorStatementId = revisionNumber == 2 ? stmtId : (string?)null,
                    clearingHouseCode = "ICE_CLEAR_US",
                    clearingFirmCode = firm,
                    accountCode = acct,
                    accountClass = "CustomerSegregated",
                    businessDate = dateText,
                    asOfUtc = $"{dateText}T22:00:00Z",
                    sourceVersion = "ice_clear_synth_1.0",
                    positions = new[]
                    {
                        new { exchangeCode = "IFED", productCode = "SYN_H", contractCode = $"SYN_H_{front:yyyyMM}", maturityPeriod = $"{front:yyyy-MM}", instrumentKind = "Future", longLots = "8", shortLots = "0", settlementPrice = revisionNumber == 1 ? "3.185" : "3.215", currencyCode = "USD", variationMarginAmount = revisionNumber == 1 ? "800.00" : "920.00" },
                        new { exchangeCode = "IFED", productCode = "SYN_H", contractCode = $"SYN_H_{next:yyyyMM}", maturityPeriod = $"{next:yyyy-MM}", instrumentKind = "Future", longLots = "0", shortLots = "4", settlementPrice = revisionNumber == 1 ? "3.260" : "3.285", currencyCode = "USD", variationMarginAmount = revisionNumber == 1 ? "-300.00" : "-360.00" }
                    },
                    requirements = new[]
                    {
                        new { component = "InitialMargin", currencyCode = "USD", amount = "14628.00", methodCode = "ice_irm2_api_v1", programCode = "ICE_ENERGY" },
                        new { component = "VariationMargin", currencyCode = "USD", amount = revisionNumber == 1 ? "500.00" : "560.00", methodCode = "ice_vm", programCode = "ICE_ENERGY" }
                    }
                }
            }
        });
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}
