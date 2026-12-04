using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using OpenEtrm.Api.Connectors;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api.Margin;

/// <summary>
/// Clean-room HTTP/JSON adapter for delegating bilateral ISDA SIMM CRIF sensitivity payloads
/// to a user-configured licensed external SIMM engine or an explicitly permitted synthetic loopback proxy.
/// Enforces strict separation between Posted and Received IM directions, exact position manifest coverage, and currency parity.
/// </summary>
public sealed class ExternalSimmMarginAdapter : IMarginMethodologyAdapter
{
    public const string MethodVersion = "isda_simm_external_api_v1";

    private readonly HttpClient http;
    private readonly MarginEngineConnectionSettings settings;

    public MarginAdapterDescriptor Descriptor { get; }

    public ExternalSimmMarginAdapter(HttpClient http, MarginEngineConnectionSettings settings, string adapterId = "isda_simm_external_proxy")
    {
        this.http = http ?? throw new MarketDataException("margin_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("margin_configuration", "Supply explicit external SIMM connection settings.");
        Descriptor = new(
            adapterId,
            MarginMethodFamily.IsdaSimm,
            MethodVersion,
            [settings.ResultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room external SIMM API adapter using CRIF-style sensitivity handoff. Grants no ISDA SIMM license.");
    }

    public async Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.IsdaSimm || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method does not match external SIMM adapter.");
        if (request.Scope.Direction == MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "Bilateral SIMM requires separate Posted or Received direction.");
        if (request.Scope.GrossPositionMargined)
            throw new MarketDataException("margin_scope_mismatch", "Bilateral SIMM requires netted agreement scope (grossPositionMargined = false).");
        if (request.Positions.IsEmpty)
            throw new MarketDataException("margin_request", "External SIMM adapter requires an explicit position manifest matching all sensitivities.");
        if (request.Sensitivities.IsEmpty)
            throw new MarketDataException("margin_sensitivities_missing", "External SIMM adapter requires explicit typed sensitivities.");
        if (settings.AllowSyntheticLoopback && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy SIMM evaluation.");

        var positionIds = request.Positions.Select(p => p.PositionId).ToHashSet();
        var coveredIds = new HashSet<Guid>();
        foreach (var s in request.Sensitivities)
        {
            if (!positionIds.Contains(s.PositionId))
                throw new MarketDataException("margin_position_unmapped", $"Sensitivity references position {s.PositionId} outside the request manifest.");
            coveredIds.Add(s.PositionId);
            if (s.Amount.Currency != request.CalculationCurrency)
                throw new MarketDataException("margin_currency_mismatch", "All external SIMM sensitivities must match the calculation currency.");
        }
        if (coveredIds.Count != positionIds.Count)
            throw new MarketDataException("margin_position_unmapped",
                "Every position in the external SIMM request manifest must have at least one typed sensitivity; uncovered positions cannot be stamped as covered.");

        var baseUri = settings.ValidateAndParseBaseUri();
        var endpoint = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/simm/calculate");
        var inputSha = request.ComputeInputSha256();

        var wirePayload = JsonSerializer.Serialize(new
        {
            requestId = request.RequestId,
            methodVersion = request.MethodVersion,
            parameterSetVersion = request.ParameterSetVersion,
            direction = request.Scope.Direction.ToString(),
            effectiveDate = request.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            valuationAtUtc = ConnectorValidation.FormatUtc(request.ValuationAtUtc),
            knowledgeCutoffUtc = ConnectorValidation.FormatUtc(request.KnowledgeCutoffUtc),
            currency = request.CalculationCurrency.Code.ToUpperInvariant(),
            accountCode = request.Scope.AccountCode,
            sensitivities = request.Sensitivities.Select(s => new
            {
                positionId = s.PositionId,
                riskClass = s.RiskClass.ToString(),
                sensitivityKind = s.SensitivityKind.ToString(),
                bucket = s.BucketCode,
                qualifier = s.Qualifier,
                label1 = s.Label1,
                label2 = s.Label2,
                amount = s.Amount.ToExactString(),
                currency = s.Amount.Currency.Code.ToUpperInvariant()
            })
        });

        using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(wirePayload, Encoding.UTF8, "application/json")
        };
        httpReq.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);

        var (bytes, docSha, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, httpReq, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "margin_authentication", "margin_entitlement", "margin_rate_limit",
            "margin_provider_unavailable", "margin_response_limit", "margin_proxy_not_permitted", ct);

        return MarginWireReceiptParser.Parse(
            bytes, docSha, endpoint.AbsoluteUri, receivedAt, inputSha,
            request, Descriptor, settings.ResultKind, settings.AllowSyntheticLoopback);
    }
}

/// <summary>
/// Deterministic synthetic loopback HTTP proxy for external CRIF-style SIMM sensitivity handoff.
/// Uses explicitly synthetic linear weight (20x) in exact rational SignedRatio arithmetic; contains zero ISDA calibration weights.
/// </summary>
public sealed class SyntheticSimmProxyHandler(string currency = "USD") : HttpMessageHandler
{
    private static readonly SignedRatio SyntheticWeight = new(20, 1);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return new HttpResponseMessage(HttpStatusCode.Unauthorized);

        var body = await request.Content!.ReadAsStringAsync(ct);
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var requestId = root.GetProperty("requestId").GetString()!;
        var parameterSetVersion = root.GetProperty("parameterSetVersion").GetString()!;
        var effectiveDate = root.GetProperty("effectiveDate").GetString()!;

        var byClass = new Dictionary<string, SignedRatio>(StringComparer.Ordinal);
        foreach (var s in root.GetProperty("sensitivities").EnumerateArray())
        {
            var rc = s.GetProperty("riskClass").GetString()!;
            var amt = MarginWireReceiptParser.ParseRatio(s.GetProperty("amount").GetString()!);
            var absAmt = new SignedRatio(BigInteger.Abs(amt.Numerator), amt.Denominator);
            var weighted = absAmt * SyntheticWeight;
            byClass[rc] = byClass.TryGetValue(rc, out var prev) ? prev + weighted : weighted;
        }

        var totalIm = SignedRatio.Zero;
        var groups = new List<object>();
        foreach (var kv in byClass.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            totalIm += kv.Value;
            var formatted = MarginWireReceiptParser.FormatDecimal(kv.Value);
            groups.Add(new
            {
                groupCode = kv.Key,
                standaloneRequirement = formatted,
                portfolioRequirement = formatted,
                bindingScenarioLabel = "synthetic_simm_proxy",
                components = new[] { new { component = "InitialMargin", amount = formatted, explanation = $"Synthetic SIMM proxy ({kv.Key})" } }
            });
        }

        var payload = JsonSerializer.Serialize(new
        {
            requestId,
            effectiveDate,
            parameterSetVersion,
            currency,
            softwareVersion = "openetrm_synthetic_simm_proxy_1.0",
            publicationDate = effectiveDate,
            publishedAtUtc = $"{effectiveDate}T00:00:00.000000Z",
            initialMargin = MarginWireReceiptParser.FormatDecimal(totalIm),
            groups
        });

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return response;
    }
}
