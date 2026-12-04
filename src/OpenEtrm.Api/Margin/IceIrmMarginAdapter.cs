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
/// Clean-room HTTP/JSON adapter for ICE Clear IRM 1 and IRM 2 margin engines.
/// Targets a user-configured licensed ICE margin endpoint or an explicitly permitted synthetic loopback proxy.
/// Never falls back silently when entitlement, parameters or connectivity fail.
/// </summary>
public sealed class IceIrmMarginAdapter : IMarginMethodologyAdapter
{
    public const string Irm1MethodVersion = "ice_irm1_api_v1";
    public const string Irm2MethodVersion = "ice_irm2_api_v1";

    private readonly HttpClient http;
    private readonly MarginEngineConnectionSettings settings;
    private readonly MarginMethodFamily methodFamily;
    private readonly string expectedMethodVersion;

    public MarginAdapterDescriptor Descriptor { get; }

    public IceIrmMarginAdapter(
        HttpClient http,
        MarginEngineConnectionSettings settings,
        MarginMethodFamily methodFamily,
        string? adapterId = null)
    {
        if (methodFamily is not (MarginMethodFamily.IceIrm1 or MarginMethodFamily.IceIrm2))
            throw new MarketDataException("margin_policy_unsupported", "IceIrmMarginAdapter supports only IceIrm1 or IceIrm2.");
        this.http = http ?? throw new MarketDataException("margin_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("margin_configuration", "Supply explicit ICE IRM connection settings.");
        this.methodFamily = methodFamily;
        expectedMethodVersion = methodFamily == MarginMethodFamily.IceIrm2 ? Irm2MethodVersion : Irm1MethodVersion;
        Descriptor = new(
            adapterId ?? (methodFamily == MarginMethodFamily.IceIrm2 ? "ice_irm2_proxy" : "ice_irm1_proxy"),
            methodFamily,
            expectedMethodVersion,
            [settings.ResultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room ICE IRM 1 / IRM 2 API proxy adapter. Open-source code ships no ICE SDK, risk parameters or IRM license.");
    }

    public async Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != methodFamily || request.MethodVersion != expectedMethodVersion)
            throw new MarketDataException("margin_policy_unsupported", $"Request method does not match ICE adapter ({methodFamily}/{expectedMethodVersion}).");
        if (request.Scope.Direction != MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "ICE IRM requires ClearedAccountRequirement scope.");
        if (settings.AllowSyntheticLoopback && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy margin evaluation.");

        var baseUri = settings.ValidateAndParseBaseUri();
        var route = methodFamily == MarginMethodFamily.IceIrm2 ? "irm2/calculate" : "irm1/calculate";
        var endpoint = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/{route}");
        var inputSha = request.ComputeInputSha256();

        var wirePayload = JsonSerializer.Serialize(new
        {
            requestId = request.RequestId,
            methodFamily = methodFamily.ToString(),
            methodVersion = request.MethodVersion,
            parameterSetVersion = request.ParameterSetVersion,
            purpose = request.Purpose.ToString(),
            effectiveDate = request.EffectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            valuationAtUtc = ConnectorValidation.FormatUtc(request.ValuationAtUtc),
            knowledgeCutoffUtc = ConnectorValidation.FormatUtc(request.KnowledgeCutoffUtc),
            currency = request.CalculationCurrency.Code.ToUpperInvariant(),
            clearingHouse = request.Scope.ClearingHouseCode,
            clearingFirm = request.Scope.ClearingFirmCode,
            accountCode = request.Scope.AccountCode,
            accountClass = request.Scope.AccountClass?.ToString(),
            programCode = request.Scope.ProgramCode,
            programVersion = request.Scope.ProgramVersion,
            grossPositionMargined = request.Scope.GrossPositionMargined,
            positions = request.Positions.Select(p => new
            {
                positionId = p.PositionId,
                exchangeCode = p.ExchangeCode,
                productCode = p.ProductCode,
                contractCode = p.ContractCode,
                maturityPeriod = p.MaturityPeriod,
                instrumentKind = p.InstrumentKind.ToString(),
                optionRight = p.OptionRight?.ToString(),
                strikePrice = p.StrikePrice?.ToString(),
                offsetGroupCode = p.OffsetGroupCode,
                longLots = p.LongLots.ToString(),
                shortLots = p.ShortLots.ToString(),
                netLots = p.NetLots.ToString()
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
/// Deterministic synthetic loopback HTTP proxy simulating ICE Clear IRM 1 and IRM 2 margin engines
/// using exact rational SignedRatio arithmetic.
/// </summary>
public sealed class SyntheticIceIrmProxyHandler(string currency = "USD") : HttpMessageHandler
{
    private static readonly SignedRatio Irm2OffsetFactor = new(3, 10);
    private static readonly SignedRatio Irm2LiquidityRate = new(4, 100);
    private static readonly SignedRatio Irm2ConcentrationRate = new(2, 100);
    private static readonly SignedRatio ConcentrationLotThreshold = new(10, 1);
    private static readonly SignedRatio Irm1SpreadRate = new(250, 1);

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
        var methodFamily = root.GetProperty("methodFamily").GetString()!;
        var gross = root.GetProperty("grossPositionMargined").GetBoolean();

        var groups = new Dictionary<string, (SignedRatio LongRisk, SignedRatio ShortRisk, SignedRatio LongLots, SignedRatio ShortLots, SignedRatio NetRisk)>(StringComparer.Ordinal);
        foreach (var p in root.GetProperty("positions").EnumerateArray())
        {
            var groupCode = p.GetProperty("offsetGroupCode").GetString()!;
            var product = p.GetProperty("productCode").GetString()!;
            var longLots = MarginWireReceiptParser.ToRatio(ExactDecimal.Parse(p.GetProperty("longLots").GetString()!));
            var shortLots = MarginWireReceiptParser.ToRatio(ExactDecimal.Parse(p.GetProperty("shortLots").GetString()!));
            var netLots = MarginWireReceiptParser.ToRatio(ExactDecimal.Parse(p.GetProperty("netLots").GetString()!));
            var rate = product is "SYN_H" or "SYN_HO" ? new SignedRatio(1500, 1) : new SignedRatio(1000, 1);

            var (prevLongRisk, prevShortRisk, prevLongLots, prevShortLots, prevNetRisk) = groups.TryGetValue(groupCode, out var prev)
                ? prev
                : (SignedRatio.Zero, SignedRatio.Zero, SignedRatio.Zero, SignedRatio.Zero, SignedRatio.Zero);
            groups[groupCode] = (
                prevLongRisk + (longLots * rate),
                prevShortRisk + (shortLots * rate),
                prevLongLots + longLots,
                prevShortLots + shortLots,
                prevNetRisk + (netLots * rate));
        }

        var totalIm = SignedRatio.Zero;
        var groupOutputs = new List<object>();

        foreach (var kv in groups.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var (longRisk, shortRisk, longLots, shortLots, netRisk) = kv.Value;
            var standalone = longRisk + shortRisk;
            var absLots = longLots + shortLots;

            if (methodFamily == nameof(MarginMethodFamily.IceIrm2))
            {
                var fhsRisk = gross
                    ? standalone
                    : (longRisk.CompareTo(shortRisk) >= 0
                        ? longRisk + (shortRisk * Irm2OffsetFactor)
                        : shortRisk + (longRisk * Irm2OffsetFactor));
                var liquidity = fhsRisk * Irm2LiquidityRate;
                var concentration = absLots.CompareTo(ConcentrationLotThreshold) > 0 ? fhsRisk * Irm2ConcentrationRate : SignedRatio.Zero;
                var groupReq = fhsRisk + liquidity + concentration;
                totalIm += groupReq;

                groupOutputs.Add(new
                {
                    groupCode = kv.Key,
                    standaloneRequirement = MarginWireReceiptParser.FormatDecimal(standalone),
                    portfolioRequirement = MarginWireReceiptParser.FormatDecimal(groupReq),
                    bindingScenarioLabel = "synthetic_irm2_fhs",
                    components = new object[]
                    {
                        new { component = "InitialMargin", amount = MarginWireReceiptParser.FormatDecimal(fhsRisk), explanation = "Synthetic IRM 2 filtered historical risk" },
                        new { component = "LiquidityAddOn", amount = MarginWireReceiptParser.FormatDecimal(liquidity), explanation = "Synthetic IRM 2 liquidity add-on (4%)" },
                        new { component = "ConcentrationAddOn", amount = MarginWireReceiptParser.FormatDecimal(concentration), explanation = "Synthetic IRM 2 concentration add-on (2% above 10 lots)" }
                    }
                });
            }
            else
            {
                var absNetRisk = new SignedRatio(BigInteger.Abs(netRisk.Numerator), netRisk.Denominator);
                var scan = gross ? standalone : absNetRisk;
                var matchedSpreads = gross ? SignedRatio.Zero : (longLots.CompareTo(shortLots) <= 0 ? longLots : shortLots);
                var spreadCharge = matchedSpreads * Irm1SpreadRate;
                var groupReq = scan + spreadCharge;
                totalIm += groupReq;

                groupOutputs.Add(new
                {
                    groupCode = kv.Key,
                    standaloneRequirement = MarginWireReceiptParser.FormatDecimal(standalone),
                    portfolioRequirement = MarginWireReceiptParser.FormatDecimal(groupReq),
                    bindingScenarioLabel = "synthetic_irm1_scan",
                    components = new object[]
                    {
                        new { component = "InitialMargin", amount = MarginWireReceiptParser.FormatDecimal(scan), explanation = "Synthetic IRM 1 scanning risk" },
                        new { component = "DeliveryAddOn", amount = MarginWireReceiptParser.FormatDecimal(spreadCharge), explanation = "Synthetic IRM 1 calendar spread charge" }
                    }
                });
            }
        }

        var payload = JsonSerializer.Serialize(new
        {
            requestId,
            effectiveDate,
            parameterSetVersion,
            currency,
            softwareVersion = methodFamily == nameof(MarginMethodFamily.IceIrm2)
                ? "openetrm_synthetic_ice_irm2_proxy_1.0"
                : "openetrm_synthetic_ice_irm1_proxy_1.0",
            publicationDate = effectiveDate,
            publishedAtUtc = $"{effectiveDate}T00:00:00.000000Z",
            initialMargin = MarginWireReceiptParser.FormatDecimal(totalIm),
            maintenanceMargin = MarginWireReceiptParser.FormatDecimal(totalIm),
            groups = groupOutputs
        });

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return response;
    }
}
