using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

namespace OpenEtrm.Api.Connectors;

/// <summary>
/// Clean-room CME STP / ClearPort FIXML TradeCaptureReport (TrdCaptRpt) connector.
/// Uses public FIXML 5.0 SP2 structural conventions; ships no proprietary CME schemas, credentials or market data.
/// </summary>
public sealed class CmeStpTradeCaptureAdapter : IExchangeTradeCaptureConnector
{
    public const string ProtocolVersion = "fixml_trdcaptrpt_clean_room_v1";

    private readonly HttpClient http;
    private readonly ExchangeApiConnectionSettings settings;

    public ConnectorDescriptor Descriptor { get; }

    public CmeStpTradeCaptureAdapter(HttpClient http, ExchangeApiConnectionSettings settings, string connectorId = "cme_stp_fixml")
    {
        this.http = http ?? throw new MarketDataException("connector_configuration", "Supply an explicit HttpClient.");
        this.settings = settings ?? throw new MarketDataException("connector_configuration", "Supply explicit CME STP settings.");
        Descriptor = new(
            "CME",
            connectorId,
            ProtocolVersion,
            [ConnectorCapability.TradeCapture],
            settings.Provenance,
            requiresEntitlement: !settings.AllowSyntheticLoopback,
            "Clean-room CME STP FIXML trade-capture adapter. Open-source code grants no CME Group API access or data license.");
    }

    public async Task<TradeCaptureBatch> FetchExecutionsAsync(TradeCaptureQuery query, CancellationToken ct)
    {
        if (query is null) throw new MarketDataException("connector_query", "Supply an explicit trade capture query.");
        var baseUri = settings.ValidateAndParseBaseUri();
        var started = ConnectorValidation.UtcNowMicros();

        var queryUri = new Uri($"{baseUri.AbsoluteUri.TrimEnd('/')}/trades?exchange={Uri.EscapeDataString(query.ExchangeCode)}&account={Uri.EscapeDataString(query.AccountCode)}&from={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.FromUtc))}&through={Uri.EscapeDataString(ConnectorValidation.FormatUtc(query.ThroughUtc))}&limit={query.MaximumRecords}" +
            (query.Cursor is null ? "" : $"&cursor={Uri.EscapeDataString(query.Cursor)}"));

        using var req = new HttpRequestMessage(HttpMethod.Get, queryUri);
        req.Headers.Authorization = ConnectorHttpGuard.BasicAuth(settings.ClientId, settings.ClientSecret);
        req.Headers.Accept.ParseAdd("application/xml");

        var (bytes, sha256, receivedAt) = await ConnectorHttpGuard.SendBoundedAsync(
            http, req, settings.MaximumResponseBytes, settings.AllowSyntheticLoopback,
            "connector_authentication", "connector_entitlement", "connector_rate_limit",
            "connector_unavailable", "connector_limit", "connector_proxy_not_permitted", ct);

        var xml = ConnectorHttpGuard.ParseSafeXml(bytes, "connector_response");
        var root = xml.Root;
        if (root is null || root.Name.LocalName != "FIXML")
            throw ResponseError("Expected FIXML root element.");

        var rootChildren = root.Elements().ToArray();
        var batches = rootChildren.Where(e => e.Name.LocalName == "Batch").ToArray();
        if (batches.Length > 1)
            throw ResponseError("FIXML response contains multiple Batch elements.");

        XElement batchElem;
        if (batches.Length == 1)
        {
            if (rootChildren.Length != 1)
                throw ResponseError("FIXML response with a Batch element cannot contain unrecognized or sibling elements.");
            batchElem = batches[0];
        }
        else
        {
            batchElem = root;
        }

        var reportElements = batchElem.Elements().ToArray();
        if (reportElements.Any(e => e.Name.LocalName != "TrdCaptRpt"))
            throw ResponseError("FIXML batch contains unrecognized or error/ack elements; refusing partial or silent empty interpretation.");

        var rawNextCursor = batchElem.Attribute("NextCursor")?.Value;
        var nextCursor = string.IsNullOrEmpty(rawNextCursor) ? null : rawNextCursor;
        var completeAttr = batchElem.Attribute("Complete")?.Value;
        var complete = completeAttr switch
        {
            "true" => true,
            "false" => false,
            _ => throw ResponseError("FIXML batch requires an explicit Complete='true'|'false' attribute.")
        };

        var executions = ImmutableArray.CreateBuilder<CapturedTradeExecution>();
        foreach (var rpt in reportElements)
        {
            if (executions.Count >= query.MaximumRecords)
                throw new MarketDataException("connector_limit", "CME STP response exceeded the requested record bound.");
            var exec = ParseReport(rpt, sha256);
            if (exec.ExchangeCode != query.ExchangeCode || exec.AccountCode != query.AccountCode ||
                exec.ExecutedAtUtc < query.FromUtc || exec.ExecutedAtUtc > query.ThroughUtc)
                throw ResponseError("CME STP execution lies outside the requested exchange, account or UTC window.");
            executions.Add(exec);
        }

        var completed = ConnectorValidation.UtcNowMicros();
        var doc = new ConnectorEvidenceDocument(queryUri.AbsoluteUri, receivedAt, sha256, "application/xml",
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

    private static CapturedTradeExecution ParseReport(XElement rpt, string docSha)
    {
        var execId = Attr(rpt, "ExecID");
        var revisionText = Attr(rpt, "Rev");
        if (!int.TryParse(revisionText, NumberStyles.None, CultureInfo.InvariantCulture, out var rev) || rev < 1)
            throw ResponseError("Invalid FIXML execution revision.");
        var supersedes = rpt.Attribute("OrigExecID")?.Value;
        if (supersedes is "") supersedes = null;

        var status = Attr(rpt, "TransTyp") switch
        {
            "0" => ExecutionStatus.New,
            "2" => ExecutionStatus.Amended,
            "1" => ExecutionStatus.Cancelled,
            "3" => ExecutionStatus.Bust,
            _ => throw ResponseError("Unsupported FIXML TransTyp.")
        };
        if (!DateOnly.TryParseExact(Attr(rpt, "TrdDt"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var tradeDate))
            throw ResponseError("Invalid FIXML TrdDt.");
        var txnUtc = ConnectorValidation.ParseStrictUtc(Attr(rpt, "TxnTm"), "connector_response");

        var lastQty = ParseDec(Attr(rpt, "LastQty"));
        var lastPx = ParseDec(Attr(rpt, "LastPx"));
        var ccy = Attr(rpt, "Ccy");
        var unit = Attr(rpt, "PxUOM");
        var clearingHouse = Attr(rpt, "ClrHouse");

        var instElems = rpt.Elements().Where(e => e.Name.LocalName == "Instrmt").ToArray();
        if (instElems.Length != 1)
            throw ResponseError("FIXML TrdCaptRpt requires exactly one Instrmt element.");
        var inst = instElems[0];
        var productCode = Attr(inst, "Sym");
        var contractCode = Attr(inst, "ID");
        var exchangeCode = Attr(inst, "Exch");
        var mmy = FormatMaturity(Attr(inst, "MMY"));
        var kind = Attr(inst, "SecTyp") switch
        {
            "FUT" => ExecutionInstrumentKind.Future,
            "OOF" or "OPT" => ExecutionInstrumentKind.FuturesOption,
            "SWAP" => ExecutionInstrumentKind.ClearedSwap,
            _ => throw ResponseError("Unsupported FIXML SecTyp.")
        };
        ExecutionOptionRight? right = inst.Attribute("PutCall")?.Value switch
        {
            null or "" => null,
            "1" => ExecutionOptionRight.Call,
            "0" => ExecutionOptionRight.Put,
            _ => throw ResponseError("Invalid FIXML PutCall value.")
        };
        ExactDecimal? strike = inst.Attribute("StrkPx")?.Value is { Length: > 0 } s ? ParseDec(s) : null;

        var sideElems = rpt.Elements().Where(e => e.Name.LocalName == "RptSide").ToArray();
        if (sideElems.Length != 1)
            throw ResponseError("FIXML TrdCaptRpt requires exactly one RptSide element.");
        var sideElem = sideElems[0];
        var side = Attr(sideElem, "Side") switch
        {
            "1" => ExecutionSide.Buy,
            "2" => ExecutionSide.Sell,
            _ => throw ResponseError("Unsupported FIXML Side.")
        };
        var acct = Attr(sideElem, "Acct");
        ExecutionPositionEffect? posEffect = sideElem.Attribute("PosEfct")?.Value switch
        {
            null or "" => null,
            "O" => ExecutionPositionEffect.Open,
            "C" => ExecutionPositionEffect.Close,
            _ => throw ResponseError("Invalid FIXML PosEfct.")
        };

        string? clearingFirm = null, executingBroker = null, counterparty = null;
        foreach (var pty in sideElem.Elements().Where(e => e.Name.LocalName == "Pty"))
        {
            var id = Attr(pty, "ID");
            var role = Attr(pty, "R");
            switch (role)
            {
                case "4":
                    if (clearingFirm is not null) throw ResponseError("Duplicate FIXML clearing firm party role R=4.");
                    clearingFirm = id;
                    break;
                case "1":
                    if (executingBroker is not null) throw ResponseError("Duplicate FIXML executing broker party role R=1.");
                    executingBroker = id;
                    break;
                case "17":
                    if (counterparty is not null) throw ResponseError("Duplicate FIXML counterparty party role R=17.");
                    counterparty = id;
                    break;
            }
        }
        if (clearingFirm is null) throw ResponseError("FIXML RptSide requires clearing firm party role R=4.");

        return new(
            "CME", exchangeCode, clearingHouse, execId, rev, supersedes,
            tradeDate, txnUtc, kind, productCode, contractCode, mmy, right, strike,
            side, lastQty, lastPx, ccy, unit, posEffect, acct, clearingFirm, executingBroker, counterparty,
            status, docSha);
    }

    private static string FormatMaturity(string mmy) =>
        mmy.Length == 6 ? $"{mmy[..4]}-{mmy[4..6]}" :
        mmy.Length == 8 ? $"{mmy[..4]}-{mmy[4..6]}-{mmy[6..8]}" : mmy;

    private static string Attr(XElement elem, string name) =>
        elem.Attribute(name)?.Value is { Length: > 0 } value ? value : throw ResponseError($"Missing FIXML attribute '{name}'.");

    private static ExactDecimal ParseDec(string value)
    {
        try { return ExactDecimal.Parse(value); }
        catch (MarketDataException) { throw ResponseError($"Invalid FIXML decimal '{value}'."); }
    }

    private static MarketDataException ResponseError(string message) => new("connector_response", message);
}

/// <summary>
/// Deterministic synthetic loopback HTTP proxy simulating CME STP FIXML TradeCaptureReport payloads.
/// Contains strictly synthetic contracts/prices for local development and TDD; never claims live exchange data.
/// </summary>
public sealed class SyntheticCmeStpProxyHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Headers.Authorization is null)
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        const string fixml = """
            <?xml version="1.0" encoding="utf-8"?>
            <FIXML>
              <Batch Complete="true">
                <TrdCaptRpt ExecID="CME-SYNTH-1001" Rev="1" TransTyp="0" TrdDt="2040-11-15" TxnTm="2040-11-15T14:15:00Z" LastQty="10" LastPx="3.250" Ccy="USD" PxUOM="MMBtu" ClrHouse="CME_CLEARING">
                  <Instrmt Sym="SYN_NG" ID="SYN_NG_204012" Exch="NYMEX" SecTyp="FUT" MMY="204012" />
                  <RptSide Side="1" Acct="ACCT-01" PosEfct="O">
                    <Pty ID="FCM-01" R="4" />
                    <Pty ID="BRK-01" R="1" />
                  </RptSide>
                </TrdCaptRpt>
                <TrdCaptRpt ExecID="CME-SYNTH-1002" Rev="1" TransTyp="0" TrdDt="2040-11-15" TxnTm="2040-11-15T14:30:00Z" LastQty="5" LastPx="0.225" Ccy="USD" PxUOM="MMBtu" ClrHouse="CME_CLEARING">
                  <Instrmt Sym="SYN_ON" ID="SYN_ON_204012_C350" Exch="NYMEX" SecTyp="OOF" MMY="204012" PutCall="1" StrkPx="3.50" />
                  <RptSide Side="2" Acct="ACCT-01" PosEfct="O">
                    <Pty ID="FCM-01" R="4" />
                  </RptSide>
                </TrdCaptRpt>
                <TrdCaptRpt ExecID="CME-SYNTH-1001" Rev="2" OrigExecID="CME-SYNTH-1001" TransTyp="2" TrdDt="2040-11-15" TxnTm="2040-11-15T14:45:00Z" LastQty="10" LastPx="3.255" Ccy="USD" PxUOM="MMBtu" ClrHouse="CME_CLEARING">
                  <Instrmt Sym="SYN_NG" ID="SYN_NG_204012" Exch="NYMEX" SecTyp="FUT" MMY="204012" />
                  <RptSide Side="1" Acct="ACCT-01" PosEfct="O">
                    <Pty ID="FCM-01" R="4" />
                    <Pty ID="BRK-01" R="1" />
                  </RptSide>
                </TrdCaptRpt>
              </Batch>
            </FIXML>
            """;

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(fixml, Encoding.UTF8, "application/xml")
        };
        response.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
        return Task.FromResult(response);
    }
}
