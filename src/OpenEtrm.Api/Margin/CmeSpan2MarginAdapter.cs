using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenEtrm.Api.Connectors;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api.Margin;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MarginEngineConnectionSettings(
    string BaseUrl,
    string ClientId,
    string ClientSecret,
    bool AllowSyntheticLoopback,
    int MaximumResponseBytes)
{
    public override string ToString() => "External margin engine connection (credentials hidden)";

    public Uri ValidateAndParseBaseUri() =>
        ConnectorHttpGuard.ValidateEndpointAndCredentials(BaseUrl, ClientId, ClientSecret, AllowSyntheticLoopback, MaximumResponseBytes, "margin_configuration");

    public MarginResultKind ResultKind =>
        AllowSyntheticLoopback ? MarginResultKind.SyntheticProxy : MarginResultKind.ExternalMethodologyCalculation;
}

/// <summary>
/// Clean-room HTTP/JSON adapter for delegating CME SPAN 2 / CORE portfolio margin calculations
/// to a user-configured licensed endpoint or an explicitly permitted synthetic loopback proxy.
/// Never falls back silently when entitlement or connectivity fails.
/// </summary>
public sealed class CmeSpan2MarginAdapter : IMarginMethodologyAdapter
{
    public const string MethodVersion = "cme_span2_api_v1";

    private readonly HttpClient http;
    private readonly MarginEngineConnectionSettings settings;

    public MarginAdapterDescriptor Descriptor { get; }

    public CmeSpan2MarginAdapter(HttpClient http, MarginEngineConnectionSettings settings, string adapterId = "cme_span2_proxy")
    {
        this.http = http ?? throw new MarketDataException("margin_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("margin_configuration", "Supply explicit CME SPAN 2 connection settings.");
        Descriptor = new(
            adapterId,
            MarginMethodFamily.CmeSpan2,
            MethodVersion,
            [settings.ResultKind],
            supportsWhatIf: true,
            requiresExternalEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room CME SPAN 2 API proxy adapter. Open-source code ships no CME Group SDK, parameters or SPAN 2 license.");
    }

    public async Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
    {
        if (request is null) throw new MarketDataException("margin_request", "Supply an explicit margin calculation request.");
        if (request.MethodFamily != MarginMethodFamily.CmeSpan2 || request.MethodVersion != MethodVersion)
            throw new MarketDataException("margin_policy_unsupported", "Request method does not match CME SPAN 2 adapter.");
        if (request.Scope.Direction != MarginDirection.ClearedAccountRequirement)
            throw new MarketDataException("margin_scope_mismatch", "CME SPAN 2 requires ClearedAccountRequirement scope.");
        if (settings.AllowSyntheticLoopback && !request.AllowSyntheticProxy)
            throw new MarketDataException("margin_proxy_not_permitted", "Caller did not explicitly permit SyntheticProxy margin evaluation.");

        var baseUri = settings.ValidateAndParseBaseUri();
        var endpoint = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/calculate");
        var inputSha = request.ComputeInputSha256();

        var wirePayload = JsonSerializer.Serialize(new
        {
            requestId = request.RequestId,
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

internal static class MarginWireReceiptParser
{
    public static MarginAssessmentReceipt Parse(
        byte[] bytes,
        string docSha,
        string sourceUri,
        DateTimeOffset receivedAtUtc,
        string inputSha,
        MarginCalculationRequest request,
        MarginAdapterDescriptor descriptor,
        MarginResultKind resultKind,
        bool isSyntheticLoopback)
    {
        using var json = ConnectorHttpGuard.ParseStrictJson(bytes, "margin_response");
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new MarketDataException("margin_response", "Margin engine response must be a JSON object.");

        var respCurrency = ConnectorHttpGuard.RequiredString(root, "currency", "margin_response");
        if (!string.Equals(respCurrency, request.CalculationCurrency.Code, StringComparison.OrdinalIgnoreCase))
            throw new MarketDataException("margin_currency_mismatch",
                $"Margin engine returned currency {respCurrency}, expected {request.CalculationCurrency.Code}.");

        var currency = request.CalculationCurrency;
        var zero = ExactMoney.Parse("0", currency);
        var softwareVersion = ConnectorHttpGuard.RequiredString(root, "softwareVersion", "margin_response");
        if (!DateOnly.TryParseExact(ConnectorHttpGuard.RequiredString(root, "publicationDate", "margin_response"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var pubDate))
            throw new MarketDataException("margin_response", "Margin engine returned invalid publicationDate.");
        var cutoffDate = DateOnly.FromDateTime(request.KnowledgeCutoffUtc.UtcDateTime);
        if (ConnectorHttpGuard.OptionalString(root, "publishedAtUtc", "margin_response") is { } pubAtStr)
        {
            var pubAt = ConnectorValidation.ParseStrictUtc(pubAtStr, "margin_response");
            if (DateOnly.FromDateTime(pubAt.UtcDateTime) != pubDate)
                throw new MarketDataException("margin_response", "Margin engine publishedAtUtc date disagrees with publicationDate.");
            if (pubAt > request.KnowledgeCutoffUtc)
                throw new MarketDataException("margin_knowledge_cutoff",
                    "Margin engine response publishedAtUtc is after the requested knowledge cutoff.");
        }
        else if (pubDate >= cutoffDate)
        {
            throw new MarketDataException("margin_knowledge_cutoff",
                "Margin engine response omitted publishedAtUtc on or after the knowledge cutoff date; explicit UTC publication instant is required for same-day D375 cutoffs.");
        }
        if (ConnectorHttpGuard.OptionalString(root, "requestId", "margin_response") is { } respReqId &&
            (!Guid.TryParse(respReqId, out var parsedReqId) || parsedReqId != request.RequestId))
            throw new MarketDataException("margin_response", "Margin engine echoed requestId disagrees with the request.");
        if (ConnectorHttpGuard.OptionalString(root, "effectiveDate", "margin_response") is { } respEff &&
            (!DateOnly.TryParseExact(respEff, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedEff) || parsedEff != request.EffectiveDate))
            throw new MarketDataException("margin_response", "Margin engine echoed effectiveDate disagrees with the request.");
        if (ConnectorHttpGuard.OptionalString(root, "parameterSetVersion", "margin_response") is { } respVer &&
            respVer != request.ParameterSetVersion)
            throw new MarketDataException("margin_response", "Margin engine echoed parameterSetVersion disagrees with the request.");

        var rawInitial = ConnectorHttpGuard.RequiredDecimal(root, "initialMargin", "margin_response");
        var rawMaint = ConnectorHttpGuard.OptionalDecimal(root, "maintenanceMargin", "margin_response");
        var rawAddOn = ConnectorHttpGuard.OptionalDecimal(root, "intermediaryAddOn", "margin_response");
        if (rawInitial.CompareTo(default) < 0 ||
            (rawMaint is { } mRaw && mRaw.CompareTo(default) < 0) ||
            (rawAddOn is { } aRaw && aRaw.CompareTo(default) < 0))
            throw new MarketDataException("margin_response", "Margin engine returned negative initial, maintenance or add-on margin.");

        var initial = ExactMoney.FromMoney(new(rawInitial, currency))
            .RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
        ExactMoney? maintenance = rawMaint is { } mDec
            ? ExactMoney.FromMoney(new(mDec, currency)).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal)
            : null;
        ExactMoney? addOn = rawAddOn is { } aDec
            ? ExactMoney.FromMoney(new(aDec, currency)).RoundExact(request.Rounding, CashRoundingStage.PaymentTotal)
            : null;
        var total = addOn is null ? initial : initial.Add(addOn);

        var breakdowns = ImmutableArray.CreateBuilder<MarginGroupBreakdown>();
        var components = ImmutableArray.CreateBuilder<MarginComponentAmount>();
        var seenGroups = new HashSet<string>(StringComparer.Ordinal);

        if (!root.TryGetProperty("groups", out var groupsEl) || groupsEl.ValueKind != JsonValueKind.Array)
            throw new MarketDataException("margin_response", "Margin engine response must include an explicit 'groups' array covering every requested group.");

        foreach (var g in groupsEl.EnumerateArray())
        {
            if (g.ValueKind != JsonValueKind.Object)
                throw new MarketDataException("margin_response", "Margin group entry must be a JSON object.");
            var code = ConnectorHttpGuard.RequiredString(g, "groupCode", "margin_response");
            if (!seenGroups.Add(code))
                throw new MarketDataException("margin_response", $"Margin engine returned duplicate group '{code}'.");
            var rawStandalone = ConnectorHttpGuard.RequiredDecimal(g, "standaloneRequirement", "margin_response");
            var rawPortfolio = ConnectorHttpGuard.RequiredDecimal(g, "portfolioRequirement", "margin_response");
            if (rawStandalone.CompareTo(default) < 0 || rawPortfolio.CompareTo(default) < 0)
                throw new MarketDataException("margin_response", $"Margin group '{code}' returned negative requirements.");
            var standalone = ExactMoney.FromMoney(new(rawStandalone, currency))
                .RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var portfolio = ExactMoney.FromMoney(new(rawPortfolio, currency))
                .RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
            var label = ConnectorHttpGuard.OptionalString(g, "bindingScenarioLabel", "margin_response");
            var gComps = ImmutableArray.CreateBuilder<MarginComponentAmount>();
            if (g.TryGetProperty("components", out var cArr) && cArr.ValueKind != JsonValueKind.Null)
            {
                if (cArr.ValueKind != JsonValueKind.Array)
                    throw new MarketDataException("margin_response", $"Margin group '{code}' 'components' field must be an array.");
                foreach (var c in cArr.EnumerateArray())
                {
                    if (c.ValueKind != JsonValueKind.Object)
                        throw new MarketDataException("margin_response", $"Margin component entry in group '{code}' must be a JSON object.");
                    var compKind = Enum.TryParse<ClearingMarginComponent>(ConnectorHttpGuard.RequiredString(c, "component", "margin_response"), false, out var parsed) && Enum.IsDefined(parsed)
                        ? parsed : throw new MarketDataException("margin_response", "Unsupported margin component.");
                    var rawAmount = ConnectorHttpGuard.RequiredDecimal(c, "amount", "margin_response");
                    if (compKind is not (ClearingMarginComponent.VariationMargin or ClearingMarginComponent.OptionPremium) &&
                        rawAmount.CompareTo(default) < 0)
                        throw new MarketDataException("margin_response", $"Margin component '{compKind}' in group '{code}' cannot be negative.");
                    var amount = ExactMoney.FromMoney(new(rawAmount, currency))
                        .RoundExact(request.Rounding, CashRoundingStage.PaymentTotal);
                    var expl = ConnectorHttpGuard.RequiredString(c, "explanation", "margin_response");
                    var item = new MarginComponentAmount(compKind, amount, code, expl);
                    gComps.Add(item);
                    components.Add(item);
                }
            }
            breakdowns.Add(new(code, standalone, portfolio, portfolio.Subtract(standalone), label, gComps.ToImmutable()));
        }

        var expectedGroups = request.MethodFamily == MarginMethodFamily.IsdaSimm
            ? request.Sensitivities.Select(s => s.RiskClass.ToString()).ToHashSet(StringComparer.Ordinal)
            : request.Positions.Select(p => p.OffsetGroupCode).ToHashSet(StringComparer.Ordinal);
        if (!expectedGroups.SetEquals(seenGroups))
            throw new MarketDataException("margin_response",
                "Margin engine response groups do not cover the exact requested position offset groups or SIMM risk classes.");

        components.Add(new(ClearingMarginComponent.InitialMargin, initial, null, $"{descriptor.MethodFamily} initial margin"));
        var doc = new ConnectorEvidenceDocument(sourceUri, receivedAtUtc, docSha, "application/json",
            isSyntheticLoopback ? "synthetic_loopback_http" : "http_response", bytes.Length);

        return new(
            request.RequestId, descriptor.AdapterId, request.MethodFamily, request.MethodVersion,
            request.ParameterSetVersion, softwareVersion, resultKind, request.Purpose, request.Scope,
            request.EffectiveDate, pubDate, request.ValuationAtUtc, request.KnowledgeCutoffUtc,
            currency, initial, maintenance, addOn, total, breakdowns.ToImmutable(), components.ToImmutable(),
            [.. request.Positions.Select(p => p.PositionId)], inputSha, docSha, [doc], isOfficialClearingStatement: false);
    }

    internal static SignedRatio ToRatio(ExactDecimal d) => ParseRatio(d.ToString());

    internal static SignedRatio ParseRatio(string text)
    {
        var slash = text.IndexOf('/');
        if (slash > 0)
            return new(BigInteger.Parse(text[..slash], CultureInfo.InvariantCulture), BigInteger.Parse(text[(slash + 1)..], CultureInfo.InvariantCulture));
        if (!SignedRatio.TryParse(text, out var value))
            throw new MarketDataException("margin_numeric", $"Expected plain decimal or rational value, got '{text}'.");
        return value;
    }

    internal static string FormatDecimal(SignedRatio r) => r.Format(12, MidpointRounding.ToEven);
}

/// <summary>
/// Deterministic synthetic loopback HTTP proxy simulating a CME SPAN 2 portfolio margin service.
/// Applies intra-group diversification ONLY within declared OffsetGroupCode; never offsets separate groups.
/// Uses exact rational SignedRatio arithmetic to avoid intermediate ExactDecimal overflow on fractional lots.
/// </summary>
public sealed class SyntheticCmeSpan2ProxyHandler(string currency = "USD") : HttpMessageHandler
{
    private static readonly SignedRatio DiversificationWeight = new(1, 4);
    private static readonly SignedRatio LiquidityRate = new(5, 100);
    private static readonly SignedRatio ConcentrationRate = new(2, 100);
    private static readonly SignedRatio ConcentrationLotThreshold = new(10, 1);
    private static readonly SignedRatio InitialMultiplier = new(11, 10);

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
        var gross = root.GetProperty("grossPositionMargined").GetBoolean();

        var groups = new Dictionary<string, (SignedRatio LongRisk, SignedRatio ShortRisk, SignedRatio AbsLots)>(StringComparer.Ordinal);
        foreach (var p in root.GetProperty("positions").EnumerateArray())
        {
            var groupCode = p.GetProperty("offsetGroupCode").GetString()!;
            var product = p.GetProperty("productCode").GetString()!;
            var longLots = MarginWireReceiptParser.ToRatio(ExactDecimal.Parse(p.GetProperty("longLots").GetString()!));
            var shortLots = MarginWireReceiptParser.ToRatio(ExactDecimal.Parse(p.GetProperty("shortLots").GetString()!));
            var unitRate = product switch
            {
                "SYN_NG" => new SignedRatio(2000, 1),
                "SYN_CL" => new SignedRatio(5000, 1),
                _ => new SignedRatio(1000, 1)
            };
            var (prevLongRisk, prevShortRisk, prevAbsLots) = groups.TryGetValue(groupCode, out var prev)
                ? prev
                : (SignedRatio.Zero, SignedRatio.Zero, SignedRatio.Zero);
            groups[groupCode] = (prevLongRisk + (longLots * unitRate), prevShortRisk + (shortLots * unitRate), prevAbsLots + longLots + shortLots);
        }

        var totalMaint = SignedRatio.Zero;
        var groupOutputs = new List<object>();
        foreach (var kv in groups.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            var (longRisk, shortRisk, absLots) = kv.Value;
            var standalone = longRisk + shortRisk;
            var marketRisk = gross
                ? standalone
                : (longRisk.CompareTo(shortRisk) >= 0
                    ? longRisk + (shortRisk * DiversificationWeight)
                    : shortRisk + (longRisk * DiversificationWeight));
            var liquidity = marketRisk * LiquidityRate;
            var concentration = absLots.CompareTo(ConcentrationLotThreshold) > 0 ? marketRisk * ConcentrationRate : SignedRatio.Zero;
            var groupMaint = marketRisk + liquidity + concentration;
            totalMaint += groupMaint;

            groupOutputs.Add(new
            {
                groupCode = kv.Key,
                standaloneRequirement = MarginWireReceiptParser.FormatDecimal(standalone),
                portfolioRequirement = MarginWireReceiptParser.FormatDecimal(groupMaint),
                bindingScenarioLabel = "synthetic_fhs_99pct",
                components = new object[]
                {
                    new { component = "MaintenanceMargin", amount = MarginWireReceiptParser.FormatDecimal(marketRisk), explanation = "Synthetic SPAN 2 market risk" },
                    new { component = "LiquidityAddOn", amount = MarginWireReceiptParser.FormatDecimal(liquidity), explanation = "Synthetic SPAN 2 liquidity add-on (5%)" },
                    new { component = "ConcentrationAddOn", amount = MarginWireReceiptParser.FormatDecimal(concentration), explanation = "Synthetic SPAN 2 concentration add-on (2% above 10 lots)" }
                }
            });
        }

        var totalInitial = totalMaint * InitialMultiplier;
        var payload = JsonSerializer.Serialize(new
        {
            requestId,
            effectiveDate,
            parameterSetVersion,
            currency,
            softwareVersion = "openetrm_synthetic_span2_proxy_1.0",
            publicationDate = effectiveDate,
            publishedAtUtc = $"{effectiveDate}T00:00:00.000000Z",
            initialMargin = MarginWireReceiptParser.FormatDecimal(totalInitial),
            maintenanceMargin = MarginWireReceiptParser.FormatDecimal(totalMaint),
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
