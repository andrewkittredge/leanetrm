using System.Collections.Immutable;
using System.Net;
using System.Text;
using System.Text.Json;
using OpenEtrm.Api.Connectors;
using OpenEtrm.Api.Margin;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;

static class MarginProxyAdapterChecks
{
    public static async Task Run()
    {
        var rev = new ReferenceRevision(Guid.NewGuid(), Guid.NewGuid());
        var usd = new ReferenceKey(rev, "usd");
        var eur = new ReferenceKey(rev, "eur");
        var legalEntity = new ReferenceKey(rev, "le_synth");
        var counterparty = new ReferenceKey(rev, "cp_synth");
        var rounding = new CashRoundingConvention(usd, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var eurRounding = new CashRoundingConvention(eur, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var effectiveDate = new DateOnly(2040, 11, 15);
        var valuationAt = DateTimeOffset.Parse("2040-11-15T20:00:00Z");
        var knownAt = DateTimeOffset.Parse("2040-11-15T20:05:00Z");

        await CheckCmeSpan2ProxyAndNonFallback(usd, eur, legalEntity, rounding, eurRounding, effectiveDate, valuationAt, knownAt);
        await CheckIceIrm1AndIrm2Proxies(usd, legalEntity, rounding, effectiveDate, valuationAt, knownAt);
        await CheckExternalSimmProxy(usd, eur, legalEntity, counterparty, rounding, effectiveDate, valuationAt, knownAt);
        await CheckEndToEndRegistryAndClearingReconciliation(usd, legalEntity, rounding, effectiveDate, valuationAt, knownAt);

        Console.WriteLine("PASS margin proxy adapters: CME SPAN 2, ICE IRM 1/2, external SIMM proxies, strict provenance, credential hygiene and non-fallback");
    }

    static async Task CheckCmeSpan2ProxyAndNonFallback(ReferenceKey usd, ReferenceKey eur, ReferenceKey legalEntity,
        CashRoundingConvention rounding, CashRoundingConvention eurRounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var proxySettings = new MarginEngineConnectionSettings(
            "http://127.0.0.1/synthetic/cme-span2", "cme-span2-client", "secret-span2-token",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 2 * 1024 * 1024);
        Require(!proxySettings.ToString().Contains("secret-span2-token", StringComparison.Ordinal), "margin settings ToString hides credentials");

        var scope = new MarginAccountScope(legalEntity, "CME_CLEARING", "FCM-01", null, "ACCT-01",
            ClearingAccountClass.CustomerSegregated, "ENERGY_SPAN2", "2040.2", MarginDirection.ClearedAccountRequirement, false);

        var p1 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "ENERGY_GAS", ExactDecimal.Parse("10"), ExactDecimal.Parse("10"), ExactDecimal.Parse("0"));
        var p2 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204012", "2040-12",
            ExecutionInstrumentKind.Future, null, null, "ENERGY_GAS", ExactDecimal.Parse("-6"), ExactDecimal.Parse("0"), ExactDecimal.Parse("6"));

        var req = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2,
            CmeSpan2MarginAdapter.MethodVersion, "SPAN2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [p1, p2], []);

        using var http = new HttpClient(new SyntheticCmeSpan2ProxyHandler());
        var adapter = new CmeSpan2MarginAdapter(http, proxySettings);

        // Must refuse if AllowSyntheticProxy is false.
        var disallowedReq = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2,
            CmeSpan2MarginAdapter.MethodVersion, "SPAN2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: false, [p1, p2], []);
        await RefusedAsync(() => MarginAssessment.CalculateAsync(adapter, disallowedReq, CancellationToken.None), "margin_proxy_not_permitted");

        var receipt = await MarginAssessment.CalculateAsync(adapter, req, CancellationToken.None);
        Require(receipt.ResultKind == MarginResultKind.SyntheticProxy && !receipt.IsOfficialClearingStatement, "SPAN 2 proxy provenance explicit");
        Equal(receipt.MaintenanceMargin!.ToExactString(), "24610");
        Equal(receipt.InitialMargin.ToExactString(), "27071");
        Require(receipt.SourceDocuments.Length == 1 && receipt.InputSha256.Length == 64 && receipt.OutputSha256.Length == 64, "SPAN 2 receipt retains hashes and wire evidence");
        Require(!JsonSerializer.Serialize(receipt).Contains("secret-span2-token", StringComparison.Ordinal), "SPAN 2 receipt leaks no secrets");

        // Putting the same two positions in SEPARATE offset groups MUST prevent cross-group offset (36960 > 27071).
        var p1GrpA = new MarginPositionItem(p1.PositionId, p1.TradeId, p1.BindingId, p1.ExchangeCode, p1.ProductCode, p1.ContractCode, p1.MaturityPeriod,
            p1.InstrumentKind, p1.OptionRight, p1.StrikePrice, "GRP_A", p1.NetLots, p1.LongLots, p1.ShortLots);
        var p2GrpB = new MarginPositionItem(p2.PositionId, p2.TradeId, p2.BindingId, p2.ExchangeCode, p2.ProductCode, p2.ContractCode, p2.MaturityPeriod,
            p2.InstrumentKind, p2.OptionRight, p2.StrikePrice, "GRP_B", p2.NetLots, p2.LongLots, p2.ShortLots);
        var separateReq = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2,
            CmeSpan2MarginAdapter.MethodVersion, "SPAN2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [p1GrpA, p2GrpB], []);
        var separateReceipt = await MarginAssessment.CalculateAsync(adapter, separateReq, CancellationToken.None);
        Equal(separateReceipt.MaintenanceMargin!.ToExactString(), "33600");
        Equal(separateReceipt.InitialMargin.ToExactString(), "36960");

        // H11 regression: official mode (AllowSyntheticLoopback: false) refuses https://localhost loopback spoofing!
        var loopbackSpoofSettings = new MarginEngineConnectionSettings("https://localhost:8443/span2", "c", "s", AllowSyntheticLoopback: false, 2 * 1024 * 1024);
        using (var dummy = new HttpClient(new SyntheticCmeSpan2ProxyHandler()))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(dummy, loopbackSpoofSettings).CalculateAsync(disallowedReq, CancellationToken.None), "margin_configuration");

        // Live endpoint settings MUST refuse HTTP 403 with zero fallback to synthetic calculation.
        var liveSettings = new MarginEngineConnectionSettings(
            "https://margin.api.example.invalid/span2", "live-client", "live-secret",
            AllowSyntheticLoopback: false, MaximumResponseBytes: 2 * 1024 * 1024);
        using (var forbiddenHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.Forbidden, "{\"error\":\"no_entitlement\"}")))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(forbiddenHttp, liveSettings).CalculateAsync(disallowedReq, CancellationToken.None), "margin_entitlement");

        // Official-mode margin adapter MUST refuse a response carrying X-OpenEtrm-Synthetic-Proxy header.
        using (var spoofHttp = new HttpClient(new SyntheticCmeSpan2ProxyHandler()))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(spoofHttp, liveSettings).CalculateAsync(disallowedReq, CancellationToken.None), "margin_proxy_not_permitted");

        // Duplicate JSON keys, M1 malformed groups/components, Finding 4 pre-rounding negative / empty groups, and Finding 6 post-cutoff / omitted publishedAtUtc all fail closed!
        const string dupResp = "{\"currency\":\"USD\",\"currency\":\"EUR\",\"initialMargin\":\"100\",\"maintenanceMargin\":\"90\"}";
        using (var dupHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, dupResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(dupHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_response");

        const string badGroupsResp = "{\"currency\":\"USD\",\"softwareVersion\":\"1.0\",\"publicationDate\":\"2040-11-15\",\"publishedAtUtc\":\"2040-11-15T00:00:00Z\",\"initialMargin\":\"100\",\"groups\":\"invalid\"}";
        using (var badGroupsHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, badGroupsResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(badGroupsHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_response");

        const string emptyGroupsResp = "{\"currency\":\"USD\",\"softwareVersion\":\"1.0\",\"publicationDate\":\"2040-11-15\",\"publishedAtUtc\":\"2040-11-15T00:00:00Z\",\"initialMargin\":\"100\",\"groups\":[]}";
        using (var emptyGroupsHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, emptyGroupsResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(emptyGroupsHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_response");

        const string tinyNegResp = "{\"currency\":\"USD\",\"softwareVersion\":\"1.0\",\"publicationDate\":\"2040-11-15\",\"publishedAtUtc\":\"2040-11-15T00:00:00Z\",\"initialMargin\":\"-0.004\",\"groups\":[{\"groupCode\":\"ENERGY_GAS\",\"standaloneRequirement\":\"100\",\"portfolioRequirement\":\"100\"}]}";
        using (var tinyNegHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, tinyNegResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(tinyNegHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_response");

        const string lateSameDayPubResp = "{\"currency\":\"USD\",\"softwareVersion\":\"1.0\",\"publicationDate\":\"2040-11-15\",\"publishedAtUtc\":\"2040-11-15T22:00:00Z\",\"initialMargin\":\"100\",\"groups\":[{\"groupCode\":\"ENERGY_GAS\",\"standaloneRequirement\":\"100\",\"portfolioRequirement\":\"100\"}]}";
        using (var lateSameDayHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, lateSameDayPubResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(lateSameDayHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_knowledge_cutoff");

        const string omittedSameDayPubAtResp = "{\"currency\":\"USD\",\"softwareVersion\":\"1.0\",\"publicationDate\":\"2040-11-15\",\"initialMargin\":\"100\",\"groups\":[{\"groupCode\":\"ENERGY_GAS\",\"standaloneRequirement\":\"100\",\"portfolioRequirement\":\"100\"}]}";
        using (var omittedPubAtHttp = new HttpClient(new StaticJsonHandler(HttpStatusCode.OK, omittedSameDayPubAtResp)))
            await RefusedAsync(() => new CmeSpan2MarginAdapter(omittedPubAtHttp, proxySettings).CalculateAsync(req, CancellationToken.None), "margin_knowledge_cutoff");

        // Currency mismatch between request and proxy response fails closed.
        var eurReq = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2,
            CmeSpan2MarginAdapter.MethodVersion, "SPAN2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, eur, eurRounding, true, [p1, p2], []);
        await RefusedAsync(() => adapter.CalculateAsync(eurReq, CancellationToken.None), "margin_currency_mismatch");
    }

    static async Task CheckIceIrm1AndIrm2Proxies(ReferenceKey usd, ReferenceKey legalEntity,
        CashRoundingConvention rounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var proxySettings = new MarginEngineConnectionSettings(
            "http://127.0.0.1/synthetic/ice-irm", "ice-irm-client", "secret-ice-irm-token",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 2 * 1024 * 1024);

        var scope = new MarginAccountScope(legalEntity, "ICE_CLEAR_US", "FCM-02", null, "ACCT-ICE-01",
            ClearingAccountClass.CustomerSegregated, "ICE_ENERGY", "2040.1", MarginDirection.ClearedAccountRequirement, false);

        var p1 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "IFED", "SYN_H", "SYN_H_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "ICE_GAS", ExactDecimal.Parse("8"), ExactDecimal.Parse("8"), ExactDecimal.Parse("0"));
        var p2 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "IFED", "SYN_H", "SYN_H_204012", "2040-12",
            ExecutionInstrumentKind.Future, null, null, "ICE_GAS", ExactDecimal.Parse("-4"), ExactDecimal.Parse("0"), ExactDecimal.Parse("4"));

        using var http = new HttpClient(new SyntheticIceIrmProxyHandler());

        var irm2Adapter = new IceIrmMarginAdapter(http, proxySettings, MarginMethodFamily.IceIrm2);
        var irm2Req = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.IceIrm2,
            IceIrmMarginAdapter.Irm2MethodVersion, "IRM2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [p1, p2], []);
        var irm2Receipt = await MarginAssessment.CalculateAsync(irm2Adapter, irm2Req, CancellationToken.None);
        Require(irm2Receipt.ResultKind == MarginResultKind.SyntheticProxy && irm2Receipt.MethodFamily == MarginMethodFamily.IceIrm2, "ICE IRM 2 provenance");
        Equal(irm2Receipt.InitialMargin.ToExactString(), "14628");

        var irm1Adapter = new IceIrmMarginAdapter(http, proxySettings, MarginMethodFamily.IceIrm1);
        var irm1Req = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.IceIrm1,
            IceIrmMarginAdapter.Irm1MethodVersion, "IRM1-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [p1, p2], []);
        var irm1Receipt = await MarginAssessment.CalculateAsync(irm1Adapter, irm1Req, CancellationToken.None);
        Require(irm1Receipt.ResultKind == MarginResultKind.SyntheticProxy && irm1Receipt.MethodFamily == MarginMethodFamily.IceIrm1, "ICE IRM 1 provenance");
        Equal(irm1Receipt.InitialMargin.ToExactString(), "7000");

        // Cross-method request and disallowed synthetic proxy refuse.
        await RefusedAsync(() => irm2Adapter.CalculateAsync(irm1Req, CancellationToken.None), "margin_policy_unsupported");
        var irm2Disallowed = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.IceIrm2,
            IceIrmMarginAdapter.Irm2MethodVersion, "IRM2-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: false, [p1, p2], []);
        await RefusedAsync(() => irm2Adapter.CalculateAsync(irm2Disallowed, CancellationToken.None), "margin_proxy_not_permitted");
    }

    static async Task CheckExternalSimmProxy(ReferenceKey usd, ReferenceKey eur, ReferenceKey legalEntity, ReferenceKey counterparty,
        CashRoundingConvention rounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var proxySettings = new MarginEngineConnectionSettings(
            "http://127.0.0.1/synthetic/simm", "simm-client", "secret-simm",
            AllowSyntheticLoopback: true, MaximumResponseBytes: 2 * 1024 * 1024);

        var postedScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-POST",
            null, "BILATERAL_SIMM", "2040.1", MarginDirection.Posted, false);
        var receivedScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-RECV",
            null, "BILATERAL_SIMM", "2040.1", MarginDirection.Received, false);
        var posId = Guid.NewGuid();
        var pos = new MarginPositionItem(posId, Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_SWAP", "SWAP-1", "2041-01",
            ExecutionInstrumentKind.ClearedSwap, null, null, "CSA-01", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        var sens = ImmutableArray.Create(
            new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "SYN_GAS", "1Y", null, ExactMoney.Parse("100", usd)));

        using var http = new HttpClient(new SyntheticSimmProxyHandler());
        var adapter = new ExternalSimmMarginAdapter(http, proxySettings);

        var postedReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [pos], sens);

        var postedReceipt = await MarginAssessment.CalculateAsync(adapter, postedReq, CancellationToken.None);
        Equal(postedReceipt.InitialMargin.ToExactString(), "2000");
        Require(postedReceipt.Scope.Direction == MarginDirection.Posted && postedReceipt.ResultKind == MarginResultKind.SyntheticProxy, "external SIMM proxy preserves Posted direction & provenance");

        var recvReq = new MarginCalculationRequest(Guid.NewGuid(), receivedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [pos], sens);
        var recvReceipt = await MarginAssessment.CalculateAsync(adapter, recvReq, CancellationToken.None);
        Require(recvReceipt.Scope.Direction == MarginDirection.Received, "Received IM stays completely separate from Posted IM");

        // H11 regressions: mixed-currency sensitivity and unmanifested position id refuse before hitting the remote engine!
        var mixedCcyReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [pos],
            [new(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "SYN_GAS", "1Y", null, ExactMoney.Parse("100", eur))]);
        await RefusedAsync(() => adapter.CalculateAsync(mixedCcyReq, CancellationToken.None), "margin_currency_mismatch");

        var unmanifestedReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [pos],
            [new(Guid.NewGuid(), SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "SYN_GAS", "1Y", null, ExactMoney.Parse("100", usd))]);
        await RefusedAsync(() => adapter.CalculateAsync(unmanifestedReq, CancellationToken.None), "margin_position_unmapped");

        // Finding 5: External SIMM refuses GrossPositionMargined = true.
        var grossSimmScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-POST",
            null, "BILATERAL_SIMM", "2040.1", MarginDirection.Posted, true);
        var grossSimmReq = new MarginCalculationRequest(Guid.NewGuid(), grossSimmScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [pos], sens);
        await RefusedAsync(() => adapter.CalculateAsync(grossSimmReq, CancellationToken.None), "margin_scope_mismatch");

        // Finding 4: External SIMM refuses uncovered manifest position (zero sensitivities) rather than stamping it covered.
        var extraPos = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_SWAP", "SWAP-2", "2041-02",
            ExecutionInstrumentKind.ClearedSwap, null, null, "CSA-01", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        var uncoveredReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [pos, extraPos], sens);
        await RefusedAsync(() => adapter.CalculateAsync(uncoveredReq, CancellationToken.None), "margin_position_unmapped");

        var noSensReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            ExternalSimmMarginAdapter.MethodVersion, "SIMM-EXT-SYNTH-2040", MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [pos], []);
        await RefusedAsync(() => adapter.CalculateAsync(noSensReq, CancellationToken.None), "margin_sensitivities_missing");
    }

    static async Task CheckEndToEndRegistryAndClearingReconciliation(ReferenceKey usd, ReferenceKey legalEntity,
        CashRoundingConvention rounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var span2Settings = new MarginEngineConnectionSettings("http://127.0.0.1/synthetic/cme-span2", "k", "s", true, 1024 * 1024);
        var irm2Settings = new MarginEngineConnectionSettings("http://127.0.0.1/synthetic/ice-irm", "k", "s", true, 1024 * 1024);
        using var span2Http = new HttpClient(new SyntheticCmeSpan2ProxyHandler());
        using var irm2Http = new HttpClient(new SyntheticIceIrmProxyHandler());

        var registry = new MarginAdapterRegistry([
            new CmeSpan2MarginAdapter(span2Http, span2Settings, "cme_span2_synthetic"),
            new IceIrmMarginAdapter(irm2Http, irm2Settings, MarginMethodFamily.IceIrm2, "ice_irm2_synthetic")
        ]);

        var stmtSettings = new ExchangeApiConnectionSettings("http://127.0.0.1/synthetic/cme-clear", "k", "s", true, 1024 * 1024);
        using var stmtHttp = new HttpClient(new SyntheticCmeClearingStatementProxyHandler());
        var stmt = (await ExchangeConnectors.FetchStatementsAsync(new CmeClearingStatementAdapter(stmtHttp, stmtSettings),
            new(Guid.NewGuid(), "CME_CLEARING", "FCM-01", "ACCT-01", effectiveDate, 10), CancellationToken.None)).Statements.Single();

        var scope = new MarginAccountScope(legalEntity, stmt.ClearingHouseCode, stmt.ClearingFirmCode, null, stmt.AccountCode,
            stmt.AccountClass, "ENERGY_SPAN2", "2040.2", MarginDirection.ClearedAccountRequirement, false);
        var positions = stmt.Positions.Select(p => new MarginPositionItem(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), p.ExchangeCode, p.ProductCode, p.ContractCode, p.MaturityPeriod,
            p.InstrumentKind, p.OptionRight, p.StrikePrice, "ENERGY_GAS", p.NetLots, p.LongLots, p.ShortLots)).ToImmutableArray();
        var marginReceipt = await registry.CalculateAsync("cme_span2_synthetic",
            new(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2, CmeSpan2MarginAdapter.MethodVersion, "SPAN2-SYNTH-2040",
                MarginPurpose.ActualPortfolio, effectiveDate, valuationAt, knownAt, usd, rounding, true, positions, []), CancellationToken.None);

        var assessed = ImmutableArray.Create(
            new ClearingMarginRequirementLine(ClearingMarginComponent.InitialMargin, "USD", marginReceipt.InitialMargin.ToMoney().Amount, marginReceipt.MethodVersion, scope.ProgramCode),
            new ClearingMarginRequirementLine(ClearingMarginComponent.MaintenanceMargin, "USD", marginReceipt.MaintenanceMargin!.ToMoney().Amount, marginReceipt.MethodVersion, scope.ProgramCode),
            new ClearingMarginRequirementLine(ClearingMarginComponent.VariationMargin, "USD", ExactDecimal.Parse("1600.00"), "native_vm", scope.ProgramCode));

        var reconciliation = ClearingStatementReconciler.Reconcile(stmt, "CME_CLEARING", "FCM-01", "ACCT-01",
            stmt.AccountClass, effectiveDate, stmt.Positions, assessed);
        Require(reconciliation.Status == ClearingReconciliationStatus.Matched, $"end-to-end SPAN 2 proxy + clearing statement reconciliation expected Matched, got {reconciliation.Status}");
    }

    sealed class StaticJsonHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Equal(string actual, string expected) { if (actual != expected) throw new Exception($"Expected {expected}, got {actual}"); }
    static async Task RefusedAsync(Func<Task> action, string expectedCode)
    {
        try { await action(); }
        catch (MarketDataException e) when (e.Code == expectedCode) { return; }
        throw new Exception($"Expected MarketDataException({expectedCode})");
    }
}
