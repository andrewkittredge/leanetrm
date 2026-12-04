using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

/// <summary>
/// Clean-room ICE Trade Capture FIX 4.4 (MsgType 35=AE) intake adapter and frame parser.
/// Verifies exact FIX BeginString (8), BodyLength (9), third-field MsgType (35=AE), positive non-leading-zero tags
/// and mod-256 CheckSum (10) on every frame. Ships no proprietary ICE data dictionary, credentials or real market data.
/// </summary>
public sealed class IceTradeCaptureAdapter : IExchangeTradeCaptureConnector
{
    public const string ProtocolVersion = "fix44_trdcaptrpt_clean_room_v1";

    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public IceTradeCaptureAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "ice_trade_capture_fix44")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit ICE Trade Capture settings.");
        Descriptor = new(
            "ICE",
            connectorId,
            ProtocolVersion,
            [ConnectorCapability.TradeCapture],
            settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room ICE Trade Capture FIX 4.4 adapter. Open-source code grants no ICE API access or data license.");
    }

    public async Task<TradeCaptureBatch> FetchExecutionsAsync(TradeCaptureQuery query, CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit trade capture query.");
        if (query.Cursor is not null)
            throw new MarketDataException("connector_query", "ICE FIX 4.4 batch intake does not support pagination cursors.");
        var baseUri = settings.ValidateAndParseBaseUri();
        var started = ConnectorValidation.UtcNowMicros();

        var queryUri = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/fix/trades?exchange={Uri.EscapeDataString(query.ExchangeCode)}&account={Uri.EscapeDataString(query.AccountCode)}&from={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.FromUtc))}&through={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.ThroughUtc))}&limit={query.MaximumRecords}");
        using var req = new HttpRequestMessage(HttpMethod.Get, queryUri);
        req.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);

        var (bytes, sha256, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, req, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "connector_authentication", "connector_entitlement", "connector_rate_limit",
            "connector_unavailable", "connector_limit", "connector_proxy_not_permitted", ct);

        if (bytes.Length == 0)
            throw ResponseError("ICE FIX response body is empty; truncated payloads cannot be accepted as complete.");

        string text;
        try { text = new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) { throw ResponseError("FIX stream is not valid UTF-8."); }

        var frames = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (frames.Length == 0)
            throw ResponseError("ICE FIX response contained no valid FIX frames.");

        var executions = ImmutableArray.CreateBuilder<CapturedTradeExecution>();
        foreach (var rawFrame in frames)
        {
            if (executions.Count >= query.MaximumRecords)
                throw new MarketDataException("connector_limit", "ICE FIX response exceeded requested record bound.");
            var exec = ParseFix44Frame(rawFrame, sha256);
            if (exec.ExchangeCode != query.ExchangeCode || exec.AccountCode != query.AccountCode ||
                exec.ExecutedAtUtc < query.FromUtc || exec.ExecutedAtUtc > query.ThroughUtc)
                throw ResponseError("ICE FIX execution lies outside the requested exchange, account or UTC window.");
            executions.Add(exec);
        }

        var completed = ConnectorValidation.UtcNowMicros();
        var doc = new ConnectorEvidenceDocument(queryUri.AbsoluteUri, receivedAt, sha256, "text/plain",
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

        return new(receipt, executions.ToImmutable(), null, complete: true);
    }

    private const char Soh = '\u0001';

    public static CapturedTradeExecution ParseFix44Frame(string frame, string docSha)
    {
        if (string.IsNullOrEmpty(frame) || !frame.EndsWith(Soh))
            throw ResponseError("FIX 4.4 frame must terminate with SOH delimiter.");

        var checksumTagIdx = frame.LastIndexOf($"{Soh}10=", StringComparison.Ordinal);
        if (checksumTagIdx < 0) throw ResponseError("FIX 4.4 frame missing trailer tag 10.");

        var payloadBeforeChecksum = frame[..(checksumTagIdx + 1)];
        var checksumField = frame[(checksumTagIdx + 4)..^1];
        if (checksumField.Length != 3 || !int.TryParse(checksumField, NumberStyles.None, CultureInfo.InvariantCulture, out var declaredSum))
            throw ResponseError("FIX 4.4 checksum tag 10 must be three digits.");

        var wireBytesBeforeChecksum = Encoding.UTF8.GetBytes(payloadBeforeChecksum);
        var computedSum = 0;
        foreach (var b in wireBytesBeforeChecksum) computedSum = (computedSum + b) & 0xFF;
        if (computedSum != declaredSum)
            throw ResponseError("FIX 4.4 frame checksum mismatch.");

        var tags = new Dictionary<int, string>();
        var fields = frame[..^1].Split(Soh);
        if (fields.Length < 4 || fields[0] != "8=FIX.4.4" || !fields[1].StartsWith("9=", StringComparison.Ordinal) || fields[2] != "35=AE")
            throw ResponseError("FIX 4.4 frame must begin with 8=FIX.4.4, 9=BodyLength and third field 35=AE.");

        var bodyLenText = fields[1][2..];
        if (!IsCanonicalPositiveInt(bodyLenText, out var declaredBodyLen))
            throw ResponseError("Invalid FIX 4.4 tag 9 BodyLength.");

        var headerPrefixBytes = Encoding.UTF8.GetByteCount(fields[0]) + 1 + Encoding.UTF8.GetByteCount(fields[1]) + 1;
        var actualBodyLen = wireBytesBeforeChecksum.Length - headerPrefixBytes;
        if (actualBodyLen != declaredBodyLen)
            throw ResponseError("FIX 4.4 BodyLength mismatch.");

        foreach (var field in fields)
        {
            var eq = field.IndexOf('=');
            if (eq <= 0 || eq == field.Length - 1 || !IsCanonicalPositiveInt(field[..eq], out var tag))
                throw ResponseError("Malformed FIX tag=value pair.");
            if (!tags.TryAdd(tag, field[(eq + 1)..]))
                throw ResponseError($"Duplicate FIX tag {tag} in trade capture frame.");
        }

        var execId = Tag(tags, 17);
        var rev = tags.TryGetValue(9001, out var revText)
            ? (IsCanonicalPositiveInt(revText, out var r) ? r : throw ResponseError("Invalid revision tag 9001."))
            : 1;
        var status = Tag(tags, 487) switch
        {
            "0" => ExecutionStatus.New,
            "2" => ExecutionStatus.Amended,
            "1" => ExecutionStatus.Cancelled,
            "3" => ExecutionStatus.Bust,
            _ => throw ResponseError("Unsupported FIX TradeReportTransType (487).")
        };
        if (!DateOnly.TryParseExact(Tag(tags, 75), "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tradeDate))
            throw ResponseError("Invalid FIX TradeDate (75).");
        if (!DateTime.TryParseExact(Tag(tags, 60), ["yyyyMMdd-HH:mm:ss.fff", "yyyyMMdd-HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var txnDt))
            throw ResponseError("Invalid FIX TransactTime (60).");
        var txnUtc = new DateTimeOffset(DateTime.SpecifyKind(txnDt, DateTimeKind.Utc));

        var product = Tag(tags, 55);
        var contract = Tag(tags, 48);
        var exchange = Tag(tags, 207);
        var clearingHouse = Tag(tags, 9002);

        var kind = Tag(tags, 167) switch
        {
            "FUT" => ExecutionInstrumentKind.Future,
            "OPT" or "OOF" => ExecutionInstrumentKind.FuturesOption,
            "SWAP" => ExecutionInstrumentKind.ClearedSwap,
            _ => throw ResponseError("Unsupported FIX SecurityType (167).")
        };
        var rawMmy = Tag(tags, 200);
        var mmy = rawMmy.Length == 6 ? $"{rawMmy[..4]}-{rawMmy[4..6]}" :
                  rawMmy.Length == 8 ? $"{rawMmy[..4]}-{rawMmy[4..6]}-{rawMmy[6..8]}" : rawMmy;

        ExecutionOptionRight? right = tags.TryGetValue(201, out var pc) ? pc switch
        {
            "1" => ExecutionOptionRight.Call,
            "0" => ExecutionOptionRight.Put,
            _ => throw ResponseError("Invalid FIX PutOrCall (201).")
        } : null;
        ExactDecimal? strike = tags.TryGetValue(202, out var st) ? ParseDec(st) : null;

        var side = Tag(tags, 54) switch
        {
            "1" => ExecutionSide.Buy,
            "2" => ExecutionSide.Sell,
            _ => throw ResponseError("Unsupported FIX Side (54).")
        };
        var lots = ParseDec(Tag(tags, 32));
        var price = ParseDec(Tag(tags, 31));
        var ccy = Tag(tags, 15);
        var unit = Tag(tags, 996);
        var account = Tag(tags, 1);
        var clearingFirm = Tag(tags, 439);
        tags.TryGetValue(76, out var execBroker);
        ExecutionPositionEffect? posEffect = tags.TryGetValue(77, out var pe) ? pe switch
        {
            "O" => ExecutionPositionEffect.Open,
            "C" => ExecutionPositionEffect.Close,
            _ => throw ResponseError("Invalid FIX PositionEffect (77).")
        } : null;

        return new("ICE", exchange, clearingHouse, execId, rev, null, tradeDate, txnUtc,
            kind, product, contract, mmy, right, strike, side, lots, price, ccy, unit, posEffect,
            account, clearingFirm, execBroker, null, status, docSha);
    }

    private static bool IsCanonicalPositiveInt(string text, out int value)
    {
        value = 0;
        if (text.Length == 0 || text[0] == '0') return false;
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1;
    }

    private static string Tag(Dictionary<int, string> tags, int tag) =>
        tags.TryGetValue(tag, out var value) && value.Length > 0 ? value : throw ResponseError($"Missing mandatory FIX tag {tag}.");

    private static ExactDecimal ParseDec(string value)
    {
        try { return ExactDecimal.Parse(value); }
        catch (MarketDataException) { throw ResponseError($"Invalid FIX decimal '{value}'."); }
    }

    private static MarketDataException ResponseError(string message) => new("connector_response", message);
}

/// <summary>
/// Deterministic synthetic loopback HTTP proxy producing checksum-verified FIX 4.4 (35=AE) TradeCaptureReports.
/// </summary>
public sealed class SyntheticIceTradeCaptureProxyHandler : HttpMessageHandler
{
    private const char Soh = '\u0001';

    public static string BuildFix44TradeCaptureFrame(
        string execId, string tradeReportId, string transType, string tradeDate, string transactTime,
        string symbol, string exchange, string securityType, string mmy, string? putOrCall, string? strike,
        string side, string lastQty, string lastPx, string currency, string account, string clearingFirm, string positionEffect,
        string? clearingHouse = "ICE_CLEAR_EUROPE")
    {
        var body = new StringBuilder();
        void Add(int tag, string? value) { if (value is not null) body.Append(tag).Append('=').Append(value).Append(Soh); }
        Add(35, "AE");
        Add(17, execId);
        Add(571, tradeReportId);
        Add(487, transType);
        Add(75, tradeDate);
        Add(60, transactTime);
        Add(55, symbol);
        Add(48, $"{symbol}_{mmy}");
        Add(207, exchange);
        Add(9002, clearingHouse);
        Add(167, securityType);
        Add(200, mmy);
        Add(201, putOrCall);
        Add(202, strike);
        Add(54, side);
        Add(32, lastQty);
        Add(31, lastPx);
        Add(15, currency);
        Add(996, "MMBtu");
        Add(1, account);
        Add(439, clearingFirm);
        Add(77, positionEffect);

        var bodyStr = body.ToString();
        var headerAndBody = $"8=FIX.4.4{Soh}9={Encoding.UTF8.GetByteCount(bodyStr)}{Soh}{bodyStr}";
        var sum = 0;
        foreach (var b in Encoding.UTF8.GetBytes(headerAndBody)) sum = (sum + b) & 0xFF;
        return $"{headerAndBody}10={sum:D3}{Soh}";
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        var f1 = BuildFix44TradeCaptureFrame("ICE-SYNTH-2001", "TR-2001", "0", "20401115", "20401115-15:05:00.000",
            "SYN_H", "IFED", "FUT", "204012", null, null, "1", "8", "3.180", "USD", "ACCT-ICE-01", "FCM-02", "O");
        var f2 = BuildFix44TradeCaptureFrame("ICE-SYNTH-2002", "TR-2002", "0", "20401115", "20401115-15:10:00.000",
            "SYN_HO", "IFED", "OPT", "204012", "0", "3.00", "2", "4", "0.145", "USD", "ACCT-ICE-01", "FCM-02", "O");

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(f1 + "\n" + f2, Encoding.UTF8, "text/plain")
        };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}
