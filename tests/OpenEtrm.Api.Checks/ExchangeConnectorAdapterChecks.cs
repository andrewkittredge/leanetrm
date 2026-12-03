using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OpenEtrm.Api;
using OpenEtrm.Api.Connectors;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Power;

static class ExchangeConnectorAdapterChecks
{
    public static async Task Run()
    {
        var rev = new ReferenceRevision(Guid.NewGuid(), Guid.NewGuid());
        var usd = new ReferenceKey(rev, "usd");
        var mwh = new ReferenceKey(rev, "power_mwh");
        var powerUnit = new PriceUnit(usd, mwh, ExactDecimal.Parse("1"));
        var fromUtc = DateTimeOffset.Parse("2040-11-15T12:00:00Z");
        var throughUtc = DateTimeOffset.Parse("2040-11-15T20:00:00Z");
        var bizDate = new DateOnly(2040, 11, 15);

        await CheckCmeStpTradeCapture(fromUtc, throughUtc);
        await CheckIceFixTradeCapture(fromUtc, throughUtc);
        await CheckBrokerDropCopy(fromUtc, throughUtc);
        await CheckSettlementConnectors(bizDate);
        await CheckUnifiedIsoIntervalConnector(powerUnit);
        await CheckUnifiedReferenceConnectors();
        await CheckClearingStatements(bizDate);

        Console.WriteLine("PASS exchange connector adapters: CME STP FIXML, ICE FIX 4.4, broker drop-copy, settlements, ISO intervals, reference capture and clearing statements");
    }

    static async Task CheckCmeStpTradeCapture(DateTimeOffset fromUtc, DateTimeOffset throughUtc)
    {
        var proxySettings = new ExchangeApiConnectionSettings(
            "http://127.0.0.1/synthetic/cme-stp", "synthetic-cme-client", "super-secret-cme-value",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 1024 * 1024);
        Require(!proxySettings.ToString().Contains("super-secret-cme-value", StringComparison.Ordinal), "settings ToString hides secrets");

        // Live mode must refuse plain HTTP, H11/Finding-3 loopback variants (localhost, IPv4-mapped IPv6, 0.0.0.0, localhost., *.localhost), and L1 colons in BasicAuth client id.
        using (var dummy = new HttpClient(new SyntheticCmeStpProxyHandler()))
        {
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(dummy, proxySettings with { AllowSyntheticLoopback = false }).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_configuration");
            foreach (var badUrl in new[] { "https://localhost:8443/stp", "https://[::ffff:127.0.0.1]/stp", "https://0.0.0.0/stp", "https://[::]/stp", "https://localhost./stp", "https://sub.localhost/stp" })
            {
                await RefusedAsync(() => new CmeStpTradeCaptureAdapter(dummy,
                    new(badUrl, "c", "s", AllowSyntheticLoopback: false, 1024 * 1024)).FetchExecutionsAsync(
                    new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_configuration");
            }
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(dummy,
                proxySettings with { ClientId = "bad:id" }).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_configuration");
        }

        using var http = new HttpClient(new SyntheticCmeStpProxyHandler());
        var adapter = new CmeStpTradeCaptureAdapter(http, proxySettings);
        Require(adapter.Descriptor.ProvenanceKind == ConnectorProvenanceKind.SyntheticProxy, "loopback adapter reports synthetic provenance");

        var batch = await ExchangeConnectors.FetchExecutionsAsync(adapter, new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None);
        Require(batch.Receipt.ProvenanceKind == ConnectorProvenanceKind.SyntheticProxy && !batch.Receipt.TradingEnabled, "receipt provenance and non-trading flag enforced");
        Require(batch.Executions.Length == 3 && batch.Complete, "CME STP proxy returned 3 synthetic executions (future, option, amendment)");
        Require(batch.Executions.Any(e => e.InstrumentKind == ExecutionInstrumentKind.Future && e.ProductCode == "SYN_NG" && e.ExecutionPrice == ExactDecimal.Parse("3.250")), "CME STP future parsed");
        Require(batch.Executions.Any(e => e.InstrumentKind == ExecutionInstrumentKind.FuturesOption && e.OptionRight == ExecutionOptionRight.Call && e.StrikePrice == ExactDecimal.Parse("3.50")), "CME STP option parsed");
        Require(!JsonSerializer.Serialize(batch.Receipt).Contains("super-secret-cme-value", StringComparison.Ordinal), "receipt leaks no secrets");

        // H1 end-to-end: synthetic CME batch contains Rev 1 + Rev 2 of CME-SYNTH-1001; classifier marks Rev 2 as RevisionUpdate!
        var classified = TradeCaptureReconciler.Classify([], batch.Executions);
        Require(classified[0].Outcome == TradeCaptureIntakeOutcome.NewExecution &&
                classified[1].Outcome == TradeCaptureIntakeOutcome.NewExecution &&
                classified[2].Outcome == TradeCaptureIntakeOutcome.RevisionUpdate,
            "H1: CME STP batch classifies in-batch Rev 2 amendment as RevisionUpdate");

        // XXE / DTD injection in XML MUST be rejected!
        const string xxeXml = """<?xml version="1.0"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM "file:///etc/passwd">]><FIXML><Batch Complete="true"><TrdCaptRpt TrdID="X" ExecID="X"/></Batch></FIXML>""";
        using (var xxeHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, xxeXml, "application/xml")))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(xxeHttp, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        // Finding 2 regressions: FIXML ack/error elements, mixed Batch+sibling, and omitted Complete attribute all fail closed!
        foreach (var badFixml in new[]
        {
            """<FIXML Complete="true"><TrdCaptRptReqAck ReqStat="2"/></FIXML>""",
            """<FIXML><Batch Complete="true"/><TrdCaptRpt ExecID="E1"/></FIXML>""",
            """<FIXML><Batch></Batch></FIXML>"""
        })
        {
            using var h = new HttpClient(new StaticHandler(HttpStatusCode.OK, badFixml, "application/xml"));
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(h, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");
        }

        // M1 & H5 & H7 regressions: duplicate RptSide, duplicate Pty role R=4, date-only TxnTm, missing PxUOM all fail closed with connector_response!
        const string dupSideXml = """<FIXML><Batch Complete="true"><TrdCaptRpt ExecID="E1" Rev="1" TransTyp="0" TrdDt="2040-11-15" TxnTm="2040-11-15T14:15:00Z" LastQty="1" LastPx="3.0" Ccy="USD" PxUOM="MMBtu" ClrHouse="CME_CLEARING"><Instrmt Sym="SYN_NG" ID="C1" Exch="NYMEX" SecTyp="FUT" MMY="204012"/><RptSide Side="1" Acct="ACCT-01"><Pty ID="F1" R="4"/></RptSide><RptSide Side="2" Acct="ACCT-01"><Pty ID="F1" R="4"/></RptSide></TrdCaptRpt></Batch></FIXML>""";
        using (var h = new HttpClient(new StaticHandler(HttpStatusCode.OK, dupSideXml, "application/xml")))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(h, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        const string dateOnlyTxnXml = """<FIXML><Batch Complete="true"><TrdCaptRpt ExecID="E1" Rev="1" TransTyp="0" TrdDt="2040-11-15" TxnTm="2040-11-15" LastQty="1" LastPx="3.0" Ccy="USD" PxUOM="MMBtu" ClrHouse="CME_CLEARING"><Instrmt Sym="SYN_NG" ID="C1" Exch="NYMEX" SecTyp="FUT" MMY="204012"/><RptSide Side="1" Acct="ACCT-01"><Pty ID="F1" R="4"/></RptSide></TrdCaptRpt></Batch></FIXML>""";
        using (var h = new HttpClient(new StaticHandler(HttpStatusCode.OK, dateOnlyTxnXml, "application/xml")))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(h, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        const string missingUomXml = """<FIXML><Batch Complete="true"><TrdCaptRpt ExecID="E1" Rev="1" TransTyp="0" TrdDt="2040-11-15" TxnTm="2040-11-15T14:15:00Z" LastQty="1" LastPx="3.0" Ccy="USD" ClrHouse="CME_CLEARING"><Instrmt Sym="SYN_NG" ID="C1" Exch="NYMEX" SecTyp="FUT" MMY="204012"/><RptSide Side="1" Acct="ACCT-01"><Pty ID="F1" R="4"/></RptSide></TrdCaptRpt></Batch></FIXML>""";
        using (var h = new HttpClient(new StaticHandler(HttpStatusCode.OK, missingUomXml, "application/xml")))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(h, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        // Out-of-scope account returned by venue MUST be refused rather than silently ingested.
        await RefusedAsync(() => adapter.FetchExecutionsAsync(
            new(Guid.NewGuid(), "NYMEX", "DIFFERENT-ACCT", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        // Official-mode adapter MUST refuse a response carrying X-OpenEtrm-Synthetic-Proxy header OR redirected to loopback!
        var liveHttpsSettings = new ExchangeApiConnectionSettings("https://stp.api.example.invalid", "c", "s", AllowSyntheticLoopback: false, 1024 * 1024);
        using (var spoofHttp = new HttpClient(new SyntheticCmeStpProxyHandler()))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(spoofHttp, liveHttpsSettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_proxy_not_permitted");
        using (var redirectHttp = new HttpClient(new RedirectUriHandler(new Uri("http://127.0.0.1/spoof"), """<FIXML><Batch Complete="true"/></FIXML>""")))
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(redirectHttp, liveHttpsSettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_proxy_not_permitted");

        // HTTP 403 maps to connector_entitlement without leaking raw response body; HTTP 204 and 206 Partial Content refuse with connector_unavailable.
        using (var deniedHttp = new HttpClient(new StaticHandler(HttpStatusCode.Forbidden, "SECRET_VENDOR_TRACE_123", "text/plain")))
        {
            try
            {
                await new CmeStpTradeCaptureAdapter(deniedHttp, proxySettings).FetchExecutionsAsync(
                    new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None);
                throw new Exception("Expected entitlement refusal");
            }
            catch (MarketDataException e) when (e.Code == "connector_entitlement")
            {
                Require(!e.Message.Contains("SECRET_VENDOR_TRACE_123", StringComparison.Ordinal), "raw provider error body never leaked");
            }
        }
        foreach (var badStatus in new[] { HttpStatusCode.NoContent, HttpStatusCode.PartialContent })
        {
            using var statusHttp = new HttpClient(new StaticHandler(badStatus, """<FIXML><Batch Complete="true"/></FIXML>""", "application/xml"));
            await RefusedAsync(() => new CmeStpTradeCaptureAdapter(statusHttp, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "NYMEX", "ACCT-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_unavailable");
        }
    }

    static async Task CheckIceFixTradeCapture(DateTimeOffset fromUtc, DateTimeOffset throughUtc)
    {
        var proxySettings = new ExchangeApiConnectionSettings(
            "http://127.0.0.1/synthetic/ice-tc", "synthetic-ice-user", "super-secret-ice-value",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 1024 * 1024);

        using var http = new HttpClient(new SyntheticIceTradeCaptureProxyHandler());
        var adapter = new IceTradeCaptureAdapter(http, proxySettings);
        var batch = await ExchangeConnectors.FetchExecutionsAsync(adapter, new(Guid.NewGuid(), "IFED", "ACCT-ICE-01", fromUtc, throughUtc, null, 100), CancellationToken.None);
        Require(batch.Receipt.ProvenanceKind == ConnectorProvenanceKind.SyntheticProxy, "ICE proxy provenance");
        Require(batch.Executions.Length == 2, "ICE FIX 4.4 proxy returned 2 executions");
        Require(batch.Executions[0].ExchangeCode == "IFED" && batch.Executions[0].ClearingHouseCode == "ICE_CLEAR_EUROPE", "Finding 9: ICE IFED with explicit 9002=ICE_CLEAR_EUROPE parses cleanly");
        Require(batch.Executions[1].InstrumentKind == ExecutionInstrumentKind.FuturesOption && batch.Executions[1].OptionRight == ExecutionOptionRight.Put, "ICE FIX option parsed");

        // Finding 9 regression: missing explicit tag 9002 fails closed instead of silently defaulting clearing house!
        var noClearerFrame = SyntheticIceTradeCaptureProxyHandler.BuildFix44TradeCaptureFrame(
            "ICE-EX-98", "TR-98", "0", "20401115", "20401115-15:00:00.000", "SYN_H", "IFED", "FUT", "204012",
            null, null, "1", "10", "3.150", "USD", "ACCT-ICE-01", "FCM-ICE", "O", clearingHouse: null);
        RefusedSync(() => IceTradeCaptureAdapter.ParseFix44Frame(noClearerFrame, new string('a', 64)), "connector_response");

        // H6 regression: ICE FIX batch intake refuses non-null pagination cursor instead of silently ignoring it.
        await RefusedAsync(() => adapter.FetchExecutionsAsync(
            new(Guid.NewGuid(), "IFED", "ACCT-ICE-01", fromUtc, throughUtc, "cursor-2", 100), CancellationToken.None), "connector_query");

        // Idempotent replay classification works seamlessly on FIX executions.
        var replay = TradeCaptureReconciler.Classify(batch.Executions, batch.Executions);
        Require(replay.All(r => r.Outcome == TradeCaptureIntakeOutcome.IdempotentDuplicate), "ICE FIX replay is idempotent");

        // Tampered FIX checksum, wrong msg type, M5 empty body, M5 leading-zero tag and moved 35=AE all fail closed.
        var validFrame = SyntheticIceTradeCaptureProxyHandler.BuildFix44TradeCaptureFrame(
            "ICE-EX-99", "TR-99", "0", "20401115", "20401115-15:00:00.000", "SYN_H", "IFED", "FUT", "204012",
            null, null, "1", "10", "3.150", "USD", "ACCT-ICE-01", "FCM-ICE", "O");
        var badChecksum = validFrame[..^4] + "999\u0001";
        using (var badHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, badChecksum, "text/plain")))
            await RefusedAsync(() => new IceTradeCaptureAdapter(badHttp, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "IFED", "ACCT-ICE-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        var wrongMsgType = validFrame.Replace("\u000135=AE\u0001", "\u000135=D\u0001");
        using (var wrongTypeHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, wrongMsgType, "text/plain")))
            await RefusedAsync(() => new IceTradeCaptureAdapter(wrongTypeHttp, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "IFED", "ACCT-ICE-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        using (var emptyHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, "", "text/plain")))
            await RefusedAsync(() => new IceTradeCaptureAdapter(emptyHttp, proxySettings).FetchExecutionsAsync(
                new(Guid.NewGuid(), "IFED", "ACCT-ICE-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        // M5: Leading zero on tag 0017 or tag 0 fails closed even with valid BodyLength & CheckSum.
        var leadingZeroBody = "35=AE\u00010017=X\u0001";
        var leadingZeroHeader = $"8=FIX.4.4\u00019={Encoding.UTF8.GetByteCount(leadingZeroBody)}\u0001{leadingZeroBody}";
        var sum = Encoding.UTF8.GetBytes(leadingZeroHeader).Aggregate(0, (a, b) => (a + b) & 0xFF);
        var leadingZeroFrame = $"{leadingZeroHeader}10={sum:D3}\u0001";
        RefusedSync(() => IceTradeCaptureAdapter.ParseFix44Frame(leadingZeroFrame, new string('a', 64)), "connector_response");
    }

    static async Task CheckBrokerDropCopy(DateTimeOffset fromUtc, DateTimeOffset throughUtc)
    {
        var settings = new ExchangeApiConnectionSettings(
            "http://127.0.0.1/synthetic/broker-dc", "broker-key", "broker-secret",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 1024 * 1024);

        // L1: Null provider code throws structured connector_configuration rather than NullReferenceException.
        using (var dummy = new HttpClient(new SyntheticBrokerDropCopyProxyHandler()))
            RefusedSync(() => new BrokerDropCopyTradeCaptureAdapter(dummy, settings, null!), "connector_configuration");

        using var http = new HttpClient(new SyntheticBrokerDropCopyProxyHandler());
        var adapter = new BrokerDropCopyTradeCaptureAdapter(http, settings, "SYNTH_BROKER");
        var batch = await ExchangeConnectors.FetchExecutionsAsync(adapter, new(Guid.NewGuid(), "SYNTH_EEX", "ACCT-EU-01", fromUtc, throughUtc, null, 100), CancellationToken.None);
        Require(batch.Executions.Length == 1 && batch.Executions[0].CurrencyCode == "EUR" && batch.Executions[0].ExchangeCode == "SYNTH_EEX", "generic broker drop-copy supports arbitrary venues");

        // H6 regression: cursor is forwarded in request URL and changes InputSha256!
        Uri? capturedUri = null;
        using var captureHttp = new HttpClient(new CaptureUriHandler(uri => capturedUri = uri, new SyntheticBrokerDropCopyProxyHandler()));
        var reqId = Guid.NewGuid();
        var b1 = await new BrokerDropCopyTradeCaptureAdapter(captureHttp, settings, "SYNTH_BROKER")
            .FetchExecutionsAsync(new(reqId, "SYNTH_EEX", "ACCT-EU-01", fromUtc, throughUtc, null, 100), CancellationToken.None);
        var b2 = await new BrokerDropCopyTradeCaptureAdapter(captureHttp, settings, "SYNTH_BROKER")
            .FetchExecutionsAsync(new(reqId, "SYNTH_EEX", "ACCT-EU-01", fromUtc, throughUtc, "page-2", 100), CancellationToken.None);
        Require(capturedUri is not null && capturedUri.Query.Contains("cursor=page-2", StringComparison.Ordinal), "H6: broker drop-copy forwards pagination cursor");
        Require(b1.Receipt.InputSha256 != b2.Receipt.InputSha256, "H6: broker drop-copy cursor enters InputSha256");

        // Duplicate JSON keys and H7 string/malformed revisionNumber fail closed!
        const string dupJson = "{\"complete\":true,\"complete\":false,\"executions\":[]}";
        using (var dupHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, dupJson, "application/json")))
            await RefusedAsync(() => new BrokerDropCopyTradeCaptureAdapter(dupHttp, settings, "SYNTH_BROKER").FetchExecutionsAsync(
                new(Guid.NewGuid(), "SYNTH_EEX", "ACCT-EU-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");

        const string badRevJson = "{\"complete\":true,\"executions\":[{\"executionId\":\"E1\",\"revisionNumber\":\"2\",\"tradeDate\":\"2040-11-15\",\"executedAtUtc\":\"2040-11-15T16:00:00Z\",\"exchangeCode\":\"SYNTH_EEX\",\"clearingHouseCode\":\"SYNTH_ECC\",\"instrumentKind\":\"Future\",\"productCode\":\"P\",\"contractCode\":\"C\",\"maturityPeriod\":\"2040-12\",\"side\":\"Buy\",\"quantityLots\":\"1\",\"executionPrice\":\"1\",\"currencyCode\":\"EUR\",\"priceUnitCode\":\"MWh\",\"accountCode\":\"ACCT-EU-01\",\"clearingFirmCode\":\"F\",\"status\":\"New\"}]}";
        using (var badRevHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, badRevJson, "application/json")))
            await RefusedAsync(() => new BrokerDropCopyTradeCaptureAdapter(badRevHttp, settings, "SYNTH_BROKER").FetchExecutionsAsync(
                new(Guid.NewGuid(), "SYNTH_EEX", "ACCT-EU-01", fromUtc, throughUtc, null, 100), CancellationToken.None), "connector_response");
    }

    static async Task CheckSettlementConnectors(DateOnly bizDate)
    {
        var cmeSettings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/cme-settle", "k", "s", true, 1024 * 1024);
        using var cmeHttp = new HttpClient(new SyntheticCmeSettlementProxyHandler());
        var cmeBatch = await ExchangeConnectors.FetchSettlementsAsync(new CmeSettlementPriceAdapter(cmeHttp, cmeSettings),
            new(Guid.NewGuid(), "NYMEX", bizDate, ObservationRole.DailySettlement, ["SYN_NG", "SYN_CL"], 100), CancellationToken.None);
        Require(cmeBatch.Prices.Length == 2 && cmeBatch.Prices.All(p => p.ObservedAtUtc is null && p.Role == ObservationRole.DailySettlement),
            "CME settlement proxy retains date-only prices without inventing timestamps");

        // H5 regression: date-only string in observedAtUtc refuses instead of inventing midnight UTC!
        const string badObsJson = "{\"settlements\":[{\"exchangeCode\":\"NYMEX\",\"productCode\":\"SYN_NG\",\"contractCode\":\"SYN_NG_204012\",\"maturityPeriod\":\"2040-12\",\"instrumentKind\":\"Future\",\"businessDate\":\"2040-11-15\",\"observedAtUtc\":\"2040-11-15\",\"role\":\"DailySettlement\",\"publicationState\":\"Final\",\"revisionNumber\":1,\"price\":\"3.275\",\"currencyCode\":\"USD\",\"quoteUnitCode\":\"MMBtu\"}]}";
        using (var badObsHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, badObsJson, "application/json")))
            await RefusedAsync(() => new CmeSettlementPriceAdapter(badObsHttp, cmeSettings).FetchSettlementsAsync(
                new(Guid.NewGuid(), "NYMEX", bizDate, ObservationRole.DailySettlement, ["SYN_NG"], 100), CancellationToken.None), "connector_response");

        var iceSettings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/ice-settle", "k", "s", true, 1024 * 1024);
        using var iceHttp = new HttpClient(new SyntheticIceSettlementProxyHandler());
        var iceBatch = await ExchangeConnectors.FetchSettlementsAsync(new IceSettlementPriceAdapter(iceHttp, iceSettings),
            new(Guid.NewGuid(), "IFED", bizDate, ObservationRole.FinalContractSettlement, ["SYN_H"], 100), CancellationToken.None);
        Require(iceBatch.Prices.Length == 1 && iceBatch.Prices[0].Role == ObservationRole.FinalContractSettlement && iceBatch.Prices[0].Price == ExactDecimal.Parse("3.185"),
            "ICE settlement proxy returns exact final settlement");
    }

    static async Task CheckUnifiedIsoIntervalConnector(PriceUnit powerUnit)
    {
        var loopbackProvider = new PowerProviderSettings("PJM", "https://127.0.0.1/api", "synthetic-key", 4, null, null, null, null, null);
        var remoteProvider = new PowerProviderSettings("PJM", "https://example.invalid/api", "synthetic-key", 4, null, null, null, null, null);
        var ercotBadToken = new PowerProviderSettings("ERCOT", "https://api.ercot.example.invalid/api", "synthetic-key", 4, "https://[::ffff:127.0.0.1]/token", "cid", "scope", "acct", "sec");
        var hourly = Enumerable.Range(0, 24).Select(h => new { pnode_id = 51288, datetime_beginning_utc = $"2040-11-02T{h:D2}:00:00", total_lmp_da = "28.5", version_nbr = 1 }).ToArray();
        var payload = JsonSerializer.Serialize(new { totalRows = 24, items = hourly });
        using var http = new HttpClient(new StaticHandler(HttpStatusCode.OK, payload, "application/json"));

        // H11 & Finding 3: Rejects OperatorRetainedFile, non-loopback in SyntheticProxy mode, loopback BaseUrl or loopback TokenUrl in OfficialExchangeApi mode.
        RefusedSync(() => new IsoPowerIntervalConnector(http, () => Task.CompletedTask, loopbackProvider, 50, 100000, ConnectorProvenanceKind.OperatorRetainedFile), "connector_configuration");
        RefusedSync(() => new IsoPowerIntervalConnector(http, () => Task.CompletedTask, remoteProvider, 50, 100000, ConnectorProvenanceKind.SyntheticProxy), "connector_configuration");
        RefusedSync(() => new IsoPowerIntervalConnector(http, () => Task.CompletedTask, loopbackProvider, 50, 100000, ConnectorProvenanceKind.OfficialExchangeApi), "connector_configuration");
        RefusedSync(() => new IsoPowerIntervalConnector(http, () => Task.CompletedTask, ercotBadToken, 50, 100000, ConnectorProvenanceKind.OfficialExchangeApi), "connector_configuration");

        var connector = new IsoPowerIntervalConnector(http, () => Task.CompletedTask, loopbackProvider, 50, 100000, ConnectorProvenanceKind.SyntheticProxy);
        var query = new IntervalPriceQuery(Guid.NewGuid(), "PJM", "da_hrl_lmps", "DA", "51288", 60,
            new DateOnly(2040, 11, 2), new DateOnly(2040, 11, 2), PowerClock.Capture(TimeZoneInfo.Utc), powerUnit);
        var batch = await ExchangeConnectors.FetchIntervalsAsync(connector, query, CancellationToken.None);
        Require(batch.Intervals.Length == 24 && batch.Intervals[0].Price.Value == ExactDecimal.Parse("28.5") &&
                !batch.Receipt.TradingEnabled && batch.Receipt.Documents.IsEmpty,
            "unified ISO interval connector wraps PowerPriceClient cleanly without fabricating 0-byte evidence docs");
    }

    static async Task CheckUnifiedReferenceConnectors()
    {
        var cmeSettings = new CmeReferenceSettings("synthetic-client", "synthetic-secret", 2, 20, 1, 100000, 1000000);
        var cmePage = JsonSerializer.Serialize(new
        {
            _embedded = new { products = new[] { new { productGuid = "SYN_P1", productName = "Synthetic Gas", securityType = "FUT", exchangeClearing = "NYMEX" } } },
            _metadata = new { number = 0, size = 2, totalElements = 1, totalPages = 1 },
            _links = new { }
        });
        using var cmeHttp = new HttpClient(new CmeAuthAndPayloadHandler(cmePage));
        RefusedSync(() => new CmeReferenceDataConnector(cmeHttp, cmeSettings, ConnectorProvenanceKind.OperatorRetainedFile), "connector_configuration");
        RefusedSync(() => new CmeReferenceDataConnector(cmeHttp, cmeSettings, ConnectorProvenanceKind.SyntheticProxy), "connector_configuration");
        IReferenceDataConnector cmeRef = new CmeReferenceDataConnector(cmeHttp, cmeSettings, ConnectorProvenanceKind.OfficialExchangeApi);
        var cmeRes = await ExchangeConnectors.CaptureReferenceAsync(cmeRef, new(Guid.NewGuid(), "products", []), CancellationToken.None);
        Require(cmeRes.Items.Length == 1 && cmeRes.State == "unqualified" && !cmeRes.PointInTimeSnapshot && !cmeRes.Receipt.TradingEnabled,
            "CME reference connector wraps CmeReferenceCapture cleanly");
        await RefusedAsync(() => cmeRef.CaptureAsync(new(Guid.NewGuid(), "products", [new("NYMEX", "SYN_P1")]), CancellationToken.None), "connector_query");

        // Finding 3: CME Reference Data API refuses spoofed X-OpenEtrm-Synthetic-Proxy header!
        using var spoofCmeHttp = new HttpClient(new CmeAuthAndPayloadHandler(cmePage, addSyntheticHeader: true));
        await RefusedAsync(() => ExchangeConnectors.CaptureReferenceAsync(
            new CmeReferenceDataConnector(spoofCmeHttp, cmeSettings, ConnectorProvenanceKind.OfficialExchangeApi),
            new(Guid.NewGuid(), "products", []), CancellationToken.None), "connector_proxy_not_permitted");

        if (!OperatingSystem.IsWindows())
        {
            var dir = Directory.CreateTempSubdirectory("openetrm-unified-ice-ref-");
            try
            {
                const string csv = "\"CONTRACT SYMBOL\",\"FTD\",\"LTD\",\"FND\",\"LND\",\"FDD\",\"LDD\",\"FSD\"\r\n\"=\"\"Nov40\"\"\",\"10/02/2040\",\"11/30/2040\",\"\",\"\",\"\",\"\",\"12/04/2040\",\r\n";
                var csvPath = Path.Combine(dir.FullName, "expiry.csv");
                await File.WriteAllTextAsync(csvPath, csv);
                var hash = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(csvPath)));
                var selection = new IceReferenceSelection(10000, 10000,
                    [new("123456", "IFED", "expiry_csv", csvPath, "https://www.ice.com/api/productguide/spec/123456/expiry/csv", DateTimeOffset.UtcNow.AddMinutes(-1), hash)]);
                IReferenceDataConnector iceRef = new IceReferenceDataConnector(selection);
                var iceRes = await ExchangeConnectors.CaptureReferenceAsync(iceRef, new(Guid.NewGuid(), "website_downloads", [new("IFED", "123456")]), CancellationToken.None);
                Require(iceRes.Items.Length == 1 && iceRes.State == "unqualified" && iceRes.Receipt.ProvenanceKind == ConnectorProvenanceKind.OperatorRetainedFile,
                    "ICE reference connector wraps IceReferenceCapture cleanly");
                await RefusedAsync(() => iceRef.CaptureAsync(new(Guid.NewGuid(), "website_downloads", [new("IFED", "999999")]), CancellationToken.None), "connector_query");
            }
            finally { dir.Delete(true); }
        }
    }

    static async Task CheckClearingStatements(DateOnly bizDate)
    {
        var cmeSettings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/cme-clear", "k", "s", true, 1024 * 1024);
        using var cmeHttp = new HttpClient(new SyntheticCmeClearingStatementProxyHandler());
        var cmeStmtBatch = await ExchangeConnectors.FetchStatementsAsync(new CmeClearingStatementAdapter(cmeHttp, cmeSettings),
            new(Guid.NewGuid(), "CME_CLEARING", "FCM-01", "ACCT-01", bizDate, 10), CancellationToken.None);
        Require(cmeStmtBatch.Statements.Length == 1 && cmeStmtBatch.Statements[0].ClearingHouseCode == "CME_CLEARING", "CME clearing statement fetched");

        // M1 regression: non-object entry in positions array fails closed with connector_response rather than InvalidOperationException.
        const string badPosJson = "{\"statements\":[{\"statementId\":\"S1\",\"revisionNumber\":1,\"clearingHouseCode\":\"CME_CLEARING\",\"clearingFirmCode\":\"FCM-01\",\"accountCode\":\"ACCT-01\",\"accountClass\":\"CustomerSegregated\",\"businessDate\":\"2040-11-15\",\"asOfUtc\":\"2040-11-15T22:00:00Z\",\"sourceVersion\":\"1.0\",\"positions\":[null],\"requirements\":[]}]}";
        using (var badPosHttp = new HttpClient(new StaticHandler(HttpStatusCode.OK, badPosJson, "application/json")))
            await RefusedAsync(() => new CmeClearingStatementAdapter(badPosHttp, cmeSettings).FetchStatementsAsync(
                new(Guid.NewGuid(), "CME_CLEARING", "FCM-01", "ACCT-01", bizDate, 10), CancellationToken.None), "connector_response");

        var iceSettings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/ice-clear", "k", "s", true, 1024 * 1024);
        using var iceHttp = new HttpClient(new SyntheticIceClearingStatementProxyHandler());
        var iceStmtBatch = await ExchangeConnectors.FetchStatementsAsync(new IceClearingStatementAdapter(iceHttp, iceSettings),
            new(Guid.NewGuid(), "ICE_CLEAR_US", "FCM-02", "ACCT-ICE-01", bizDate, 10), CancellationToken.None);
        Require(iceStmtBatch.Statements.Length == 1 && iceStmtBatch.Statements[0].ClearingHouseCode == "ICE_CLEAR_US", "ICE clearing statement fetched");

        var stmt = cmeStmtBatch.Statements[0];
        var exactMatch = ClearingStatementReconciler.Reconcile(stmt, "CME_CLEARING", "FCM-01", "ACCT-01",
            stmt.AccountClass, bizDate, stmt.Positions, stmt.Requirements);
        Require(exactMatch.Status == ClearingReconciliationStatus.Matched, "identical clearing statement reconciles as Matched");
    }

    sealed class StaticHandler(HttpStatusCode status, string body, string mediaType) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, mediaType) });
    }

    sealed class RedirectUriHandler(Uri redirectedUri, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = new HttpRequestMessage(request.Method, redirectedUri),
                Content = new StringContent(body, Encoding.UTF8, "application/xml")
            });
    }

    sealed class CaptureUriHandler(Action<Uri> onUri, HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            onUri(request.RequestUri!);
            return base.SendAsync(request, ct);
        }
    }

    sealed class CmeAuthAndPayloadHandler(string payload, bool addSyntheticHeader = false) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (request.RequestUri!.Host == "auth.cmegroup.com")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"access_token\":\"synthetic-token\",\"expires_in\":3600,\"token_type\":\"Bearer\"}", Encoding.UTF8, "application/json")
                });
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
            if (addSyntheticHeader) resp.Headers.Add(ConnectorHttpGuard.SyntheticProxyHeader, "true");
            return Task.FromResult(resp);
        }
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    static void RefusedSync(Action action, string expectedCode)
    {
        try { action(); }
        catch (MarketDataException e) when (e.Code == expectedCode) { return; }
        throw new Exception($"Expected MarketDataException({expectedCode})");
    }

    static async Task RefusedAsync(Func<Task> action, string expectedCode)
    {
        try { await action(); }
        catch (MarketDataException e) when (e.Code == expectedCode) { return; }
        throw new Exception($"Expected MarketDataException({expectedCode})");
    }
}
