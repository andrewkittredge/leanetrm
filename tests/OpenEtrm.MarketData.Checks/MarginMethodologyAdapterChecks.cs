using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;
using OpenEtrm.MarketData.Margin;

internal static class MarginMethodologyAdapterChecks
{
    public static void Run()
    {
        var rev = new ReferenceRevision(Guid.NewGuid(), Guid.NewGuid());
        var usd = new ReferenceKey(rev, "usd");
        var eur = new ReferenceKey(rev, "eur");
        var jpy = new ReferenceKey(rev, "jpy");
        var legalEntity = new ReferenceKey(rev, "le_synth");
        var counterparty = new ReferenceKey(rev, "cp_synth");
        var rounding = new CashRoundingConvention(usd, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var eurRounding = new CashRoundingConvention(eur, ExactDecimal.Parse("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var jpyRounding = new CashRoundingConvention(jpy, ExactDecimal.Parse("1"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal);
        var effectiveDate = new DateOnly(2040, 11, 15);
        var valuationAt = DateTimeOffset.Parse("2040-11-15T20:00:00Z");
        var knownAt = DateTimeOffset.Parse("2040-11-15T20:05:00Z");

        CheckLegacySpanRiskArray(usd, eur, legalEntity, rounding, eurRounding, effectiveDate, valuationAt, knownAt);
        CheckBilateralStandardizedSchedule(usd, legalEntity, counterparty, rounding, effectiveDate, valuationAt, knownAt);
        CheckCleanRoomIsdaSimm(usd, jpy, legalEntity, counterparty, rounding, jpyRounding, effectiveDate, valuationAt, knownAt);
        CheckNativeFuturesPvScenarioScan();
        CheckRegistryNoSilentFallback(usd, legalEntity, rounding, effectiveDate, valuationAt, knownAt);

        Console.WriteLine("PASS margin methodology adapters: clean-room SPAN risk arrays, BCBS-IOSCO schedule, SIMM sensitivity aggregation, native RiskEngine PV scenario scan, provenance and strict non-fallback");
    }

    static void CheckLegacySpanRiskArray(ReferenceKey usd, ReferenceKey eur, ReferenceKey legalEntity,
        CashRoundingConvention rounding, CashRoundingConvention eurRounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        const string syntheticPa = """
            HEADER|OPENETRM_SYNTHETIC_SPAN_PA_V1|CME_SYNTH|2040-11-15|2040-11-15|PA-SYNTH-20401115|USD|0.35|1.10|EXCLUDE_NOV
            CC|SYN_NG|125|150
            CC|SYN_PWR|100|0
            CONTRACT|SYN_NG|NYMEX|SYN_NG|SYN_NG_204011|2040-11|FUT|||1|Y|1.0|0,0,600,500,-600,-500,1400,1200,-1400,-1200,2200,2000,-2200,-2000,-6500,7000
            CONTRACT|SYN_NG|NYMEX|SYN_NG|SYN_NG_204012|2040-12|FUT|||2|N|1.0|0,0,550,450,-550,-450,1300,1100,-1300,-1100,2000,1800,-2000,-1800,-6000,6400
            CONTRACT|SYN_NG|NYMEX|SYN_ON|SYN_ON_204012_C500|2040-12|OPT|C|5.00|2|N|-0.10|0,0,-10,-10,10,10,-20,-20,20,20,-40,-40,40,40,-100,100
            CONTRACT|SYN_PWR|NYMEX|SYN_PWR|SYN_PWR_204011|2040-11|FUT|||1|N|1.0|0,0,300,250,-300,-250,700,600,-700,-600,1200,1000,-1200,-1000,-4000,4000
            INTRA_SPREAD|SYN_NG|1|2|350
            INTER_CREDIT|SYN_NG|SYN_PWR|1|1|0.40
            """;

        var package = SpanRiskArrayParser.Parse(syntheticPa, "synthetic://span-pa-20401115", knownAt);
        Require(package.ParameterSetVersion == "PA-SYNTH-20401115" && package.Contracts.Length == 4, "parsed all 4 synthetic risk arrays");
        Require(package.ExtremeMoveCoverFraction == ExactDecimal.Parse("0.35"), "parsed explicit extreme move cover");

        // Reject malformed risk arrays: wrong scenario count, invalid cover, duplicate contract, H10 stray option right/strike on FUT, duplicate spreads.
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa.Replace(",7000", ""), "synthetic://bad", knownAt), "margin_parameter_format");
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa.Replace("|0.35|", "|1.20|"), "synthetic://bad", knownAt), "margin_parameter_format");
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa + "\nCONTRACT|SYN_NG|NYMEX|SYN_NG|SYN_NG_204011|2040-11|FUT|||1|Y|1.0|0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0", "synthetic://bad", knownAt), "margin_parameter_format");
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa + "\nCONTRACT|SYN_NG|NYMEX|SYN_NG|SYN_NG_204101|2041-01|FUT|C||1|N|1.0|0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0", "synthetic://bad-h10", knownAt), "margin_parameter_format");
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa + "\nINTRA_SPREAD|SYN_NG|2|1|400", "synthetic://dup-intra", knownAt), "margin_parameter_format");
        Refused(() => SpanRiskArrayParser.Parse(syntheticPa + "\nINTER_CREDIT|SYN_PWR|SYN_NG|1|1|0.50", "synthetic://dup-inter", knownAt), "margin_parameter_format");

        var evaluator = new SpanRiskArrayEvaluator(package, MarginResultKind.SyntheticProxy);
        var scope = new MarginAccountScope(legalEntity, "CME_CLEARING", "FCM-01", null, "ACCT-01",
            ClearingAccountClass.CustomerSegregated, "ENERGY_CLEARED", "2040.1",
            MarginDirection.ClearedAccountRequirement, grossPositionMargined: false);
        var grossScope = new MarginAccountScope(legalEntity, "CME_CLEARING", "FCM-01", null, "ACCT-01",
            ClearingAccountClass.CustomerSegregated, "ENERGY_CLEARED", "2040.1",
            MarginDirection.ClearedAccountRequirement, grossPositionMargined: true);

        var posNgNov = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("10"), ExactDecimal.Parse("10"), ExactDecimal.Parse("0"));
        var posNgDec = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204012", "2040-12",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("-6"), ExactDecimal.Parse("0"), ExactDecimal.Parse("6"));
        var posPwrNov = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_PWR", "SYN_PWR_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_PWR", ExactDecimal.Parse("-4"), ExactDecimal.Parse("0"), ExactDecimal.Parse("4"));

        MarginCalculationRequest MakeReq(
            ImmutableArray<MarginPositionItem> positions,
            bool allowSynthetic = true,
            MarginAccountScope? customScope = null,
            DateOnly? effDate = null,
            DateTimeOffset? cutoff = null,
            ReferenceKey? ccy = null,
            CashRoundingConvention? rnd = null) =>
            new(Guid.NewGuid(), customScope ?? scope, MarginMethodFamily.CmeSpanLegacy,
                SpanRiskArrayEvaluator.MethodVersion, package.ParameterSetVersion, MarginPurpose.HypotheticalWhatIf,
                effDate ?? effectiveDate, valuationAt, cutoff ?? knownAt, ccy ?? usd, rnd ?? rounding, allowSynthetic, positions, []);

        // Must refuse if caller did not explicitly permit SyntheticProxy.
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([posNgNov, posNgDec, posPwrNov], allowSynthetic: false), CancellationToken.None).GetAwaiter().GetResult(), "margin_proxy_not_permitted");

        // H8: Refuses mismatched EffectiveDate and post-cutoff parameter package retrieval!
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([posNgNov], effDate: effectiveDate.AddDays(1)), CancellationToken.None).GetAwaiter().GetResult(), "margin_parameter_missing");
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([posNgNov], cutoff: knownAt.AddMinutes(-1)), CancellationToken.None).GetAwaiter().GetResult(), "margin_knowledge_cutoff");

        // Independent hand-computed oracle: Maint = 13596, Initial = 14955.6.
        var receipt = MarginAssessment.CalculateAsync(evaluator, MakeReq([posNgNov, posNgDec, posPwrNov]), CancellationToken.None).GetAwaiter().GetResult();
        Require(receipt.ResultKind == MarginResultKind.SyntheticProxy && !receipt.IsOfficialClearingStatement, "receipt labels synthetic proxy honestly");
        Equal(receipt.MaintenanceMargin!.ToExactString(), "13596");
        Equal(receipt.InitialMargin.ToExactString(), "14955.6");
        Equal(receipt.TotalRequirement.ToExactString(), "14955.6");
        Require(receipt.InputSha256.Length == 64 && receipt.OutputSha256.Length == 64, "SHA-256 input/output digests retained");
        var ngGroup = receipt.GroupBreakdowns.Single(g => g.GroupCode == "SYN_NG");
        Require(ngGroup.BindingScenarioLabel == "scenario_16", $"expected scenario_16, got {ngGroup.BindingScenarioLabel}");
        Equal(ngGroup.StandaloneRequirement.ToExactString(), "37100");

        // Short Option Minimum (SOM) floor oracle: short 5 OTM calls -> scan = 200, SOM = 625 -> Maint = 625, Initial = 687.5.
        var shortCalls = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("-5"), ExactDecimal.Parse("0"), ExactDecimal.Parse("5"));
        var somReceipt = MarginAssessment.CalculateAsync(evaluator, MakeReq([shortCalls]), CancellationToken.None).GetAwaiter().GetResult();
        Equal(somReceipt.MaintenanceMargin!.ToExactString(), "625");
        Equal(somReceipt.InitialMargin.ToExactString(), "687.5");

        // H3 regression: in a NET account, flat (+5/-5) or net-long (+10/-4) option positions must incur ZERO Short Option Minimum!
        var flatOptions = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("0"), ExactDecimal.Parse("5"), ExactDecimal.Parse("5"));
        var flatOptReceipt = MarginAssessment.CalculateAsync(evaluator, MakeReq([flatOptions]), CancellationToken.None).GetAwaiter().GetResult();
        Equal(flatOptReceipt.MaintenanceMargin!.ToExactString(), "0");

        // Gross vs Net account segregation oracle.
        var matchedLongShort = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("0"), ExactDecimal.Parse("10"), ExactDecimal.Parse("10"));
        Equal(MarginAssessment.CalculateAsync(evaluator, MakeReq([matchedLongShort]), CancellationToken.None).GetAwaiter().GetResult().MaintenanceMargin!.ToExactString(), "0");
        var grossFlat = MarginAssessment.CalculateAsync(evaluator, MakeReq([matchedLongShort], customScope: grossScope), CancellationToken.None).GetAwaiter().GetResult();
        Equal(grossFlat.MaintenanceMargin!.ToExactString(), "50250");
        Equal(grossFlat.InitialMargin.ToExactString(), "55275");

        // Currency mismatch and unmapped contract refuse cleanly.
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([posNgNov], ccy: eur, rnd: eurRounding), CancellationToken.None).GetAwaiter().GetResult(), "margin_currency_mismatch");
        var badContract = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "UNKNOWN_CONTRACT", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([badContract]), CancellationToken.None).GetAwaiter().GetResult(), "margin_position_unmapped");

        // Zero/empty portfolio evaluates cleanly to zero with valid SHA-256 digests.
        var emptyReceipt = MarginAssessment.CalculateAsync(evaluator, MakeReq([]), CancellationToken.None).GetAwaiter().GetResult();
        Equal(emptyReceipt.InitialMargin.ToExactString(), "0");
        Equal(emptyReceipt.MaintenanceMargin!.ToExactString(), "0");

        // Non-terminating 3:1 inter-commodity ratio + H4 18-digit extreme-move cover without precision_loss.
        var ratioPa = SpanRiskArrayParser.Parse(
            syntheticPa.Replace("INTER_CREDIT|SYN_NG|SYN_PWR|1|1|0.40", "INTER_CREDIT|SYN_NG|SYN_PWR|3|1|0.30"),
            "synthetic://ratio3", knownAt);
        var ratioEval = new SpanRiskArrayEvaluator(ratioPa, MarginResultKind.SyntheticProxy);
        var ratioReceipt = MarginAssessment.CalculateAsync(ratioEval, MakeReq([posNgNov, posPwrNov]), CancellationToken.None).GetAwaiter().GetResult();
        Equal(ratioReceipt.MaintenanceMargin!.ToExactString(), "22850");
        Equal(ratioReceipt.InitialMargin.ToExactString(), "25135");

        // H4 regression: 18-fractional-digit ExtremeMoveCoverFraction with fractional scenario loss never throws precision_loss!
        var fineCoverPa = SpanRiskArrayParser.Parse(
            syntheticPa.Replace("|0.35|", "|0.333333333333333333|").Replace(",7000", ",7000.5"),
            "synthetic://fine-cover", knownAt);
        var fineReceipt = MarginAssessment.CalculateAsync(new SpanRiskArrayEvaluator(fineCoverPa, MarginResultKind.SyntheticProxy),
            MakeReq([posNgNov]), CancellationToken.None).GetAwaiter().GetResult();
        Require(fineReceipt.InitialMargin.CompareTo(ExactMoney.Parse("0", usd)) > 0, "H4: high-precision SPAN extreme cover computes without precision_loss");

        // APPLY_NOV_CREDIT: requires nonnegative OptionSettlementPrice, M2 changes InputSha256 when OptionSettlementPrice changes,
        // and H3 gross accounts NEVER cross-net Customer A's long NOV against Customer B's short option!
        Refused(() => new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("5"), ExactDecimal.Parse("5"), ExactDecimal.Parse("0"), optionSettlementPrice: ExactDecimal.Parse("-10")), "margin_position");
        Refused(() => new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"),
            optionSettlementPrice: ExactDecimal.Parse("10")), "margin_position");

        var novPa = SpanRiskArrayParser.Parse(syntheticPa.Replace("EXCLUDE_NOV", "APPLY_NOV_CREDIT"), "synthetic://nov", knownAt);
        var novEval = new SpanRiskArrayEvaluator(novPa, MarginResultKind.SyntheticProxy);
        Refused(() => MarginAssessment.CalculateAsync(novEval, MakeReq([shortCalls]), CancellationToken.None).GetAwaiter().GetResult(), "margin_parameter_missing");

        var optId = Guid.NewGuid();
        var longCalls15 = new MarginPositionItem(optId, optId, optId, "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("5"), ExactDecimal.Parse("5"), ExactDecimal.Parse("0"), optionSettlementPrice: ExactDecimal.Parse("15"));
        var longCalls25 = new MarginPositionItem(optId, optId, optId, "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("5"), ExactDecimal.Parse("5"), ExactDecimal.Parse("0"), optionSettlementPrice: ExactDecimal.Parse("25"));
        var reqNov15 = MakeReq([longCalls15]);
        var reqNov25 = new MarginCalculationRequest(reqNov15.RequestId, scope, MarginMethodFamily.CmeSpanLegacy,
            SpanRiskArrayEvaluator.MethodVersion, package.ParameterSetVersion, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [longCalls25], []);
        Require(reqNov15.ComputeInputSha256() != reqNov25.ComputeInputSha256(), "M2: OptionSettlementPrice enters InputSha256");

        var novReceipt = MarginAssessment.CalculateAsync(novEval, reqNov15, CancellationToken.None).GetAwaiter().GetResult();
        Equal(novReceipt.MaintenanceMargin!.ToExactString(), "125");
        Equal(novReceipt.InitialMargin.ToExactString(), "137.5");

        // H3 gross NOV isolation oracle:
        // Customer A: +100 long calls @ price 500 -> scan = 4000, NOV = 50000 -> leg A risk = max(0, 4000 - 50000) = 0.
        // Customer B: -5 short calls @ price 100 -> scan = 200, SOM = 625 -> risk = 625 + short liability 500 = 1125.
        // Gross account MUST require 1125 (NOT 0 from Customer A's excess NOV!).
        var custALong = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("100"), ExactDecimal.Parse("100"), ExactDecimal.Parse("0"), optionSettlementPrice: ExactDecimal.Parse("500"));
        var custBShort = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_ON", "SYN_ON_204012_C500", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("5.00"), "SYN_NG",
            ExactDecimal.Parse("-5"), ExactDecimal.Parse("0"), ExactDecimal.Parse("5"), optionSettlementPrice: ExactDecimal.Parse("100"));
        var grossNovReceipt = MarginAssessment.CalculateAsync(novEval, MakeReq([custALong, custBShort], customScope: grossScope), CancellationToken.None).GetAwaiter().GetResult();
        Equal(grossNovReceipt.MaintenanceMargin!.ToExactString(), "1125");

        // Finding 8 regressions: (a) mismatched MaturityPeriod refuses with margin_position_unmapped; (b) non-terminating rational inter-credit + 18-digit extreme cover never exceeds 500-char explanation cap.
        var wrongMatPos = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-12",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        Refused(() => MarginAssessment.CalculateAsync(evaluator, MakeReq([wrongMatPos]), CancellationToken.None).GetAwaiter().GetResult(), "margin_position_unmapped");

        var ratText = syntheticPa
            .Replace("|0.35|", "|0.333333333333333333|")
            .Replace("INTER_CREDIT|SYN_NG|SYN_PWR|1|1|0.40", "INTER_CREDIT|SYN_NG|SYN_PWR|3|1|0.666666666666666667");
        var ratPkg = SpanRiskArrayParser.Parse(ratText, "file:///synthetic/span-rat.txt", knownAt.AddMinutes(-1));
        var ratEval = new SpanRiskArrayEvaluator(ratPkg, MarginResultKind.SyntheticProxy);
        var ratRec = MarginAssessment.CalculateAsync(ratEval, MakeReq([posNgNov, posPwrNov]), CancellationToken.None).GetAwaiter().GetResult();
        Require(ratRec.Components.All(c => c.Explanation.Length <= 500), "Finding 8: high-precision rational SPAN breakdown stays within 500-char explanation cap");
    }

    static void CheckBilateralStandardizedSchedule(ReferenceKey usd, ReferenceKey legalEntity, ReferenceKey counterparty,
        CashRoundingConvention rounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var pubAt = new DateTimeOffset(effectiveDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var policy = new StandardizedSchedulePolicy(
            "bcbs_iosco_schedule_synth_v1",
            effectiveDate,
            pubAt,
            MarginDirection.Posted,
            ExactDecimal.Parse("0.4"),
            ExactDecimal.Parse("0.6"),
            ExactDecimal.Parse("0.50"),
            [new("commodity", "all", ExactDecimal.Parse("0.15")),
             new("interest_rate", "over_5y", ExactDecimal.Parse("0.04"))]);

        var adapter = new StandardizedScheduleMarginAdapter(policy, MarginResultKind.InternalEstimate);
        var postedScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-POST",
            null, "BILATERAL_IM", "2040.1", MarginDirection.Posted, false);
        var postedGrossScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-POST",
            null, "BILATERAL_IM", "2040.1", MarginDirection.Posted, true);
        var receivedScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-01-RECV",
            null, "BILATERAL_IM", "2040.1", MarginDirection.Received, false);
        var clearedScope = new MarginAccountScope(legalEntity, "CME_CLEARING", "FCM-01", null, "ACCT-01",
            ClearingAccountClass.CustomerSegregated, "CLEARED", "2040.1", MarginDirection.ClearedAccountRequirement, false);

        var p1 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_SWAP_GAS", "SWAP-1", "2041-01",
            ExecutionInstrumentKind.ClearedSwap, null, null, "CSA-01", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"),
            notionalAmount: ExactMoney.Parse("1000000", usd), assetClassCode: "commodity", maturityBucketCode: "all");
        var p2 = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_IRS", "IRS-1", "2047-01",
            ExecutionInstrumentKind.ClearedSwap, null, null, "CSA-01", ExactDecimal.Parse("-1"), ExactDecimal.Parse("0"), ExactDecimal.Parse("1"),
            notionalAmount: ExactMoney.Parse("-2000000", usd), assetClassCode: "interest_rate", maturityBucketCode: "over_5y");

        // Independent oracle: GrossIM = 150000 + 80000 = 230000; NetIM = 0.4*230000 + 0.6*0.5*230000 = 161000.
        var req = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, policy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: false, [p1, p2], []);
        var receipt = MarginAssessment.CalculateAsync(adapter, req, CancellationToken.None).GetAwaiter().GetResult();
        Equal(receipt.InitialMargin.ToExactString(), "161000");
        Require(receipt.ResultKind == MarginResultKind.InternalEstimate, "standardized schedule reports internal estimate");

        // Finding 5: GrossPositionMargined = true refuses on bilateral standardized schedule.
        var grossBilateralReq = new MarginCalculationRequest(Guid.NewGuid(), postedGrossScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, policy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [p1], []);
        Refused(() => MarginAssessment.CalculateAsync(adapter, grossBilateralReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_scope_mismatch");

        // Finding 6: Same-day post-cutoff PublishedAtUtc refuses with margin_knowledge_cutoff!
        var latePolicy = new StandardizedSchedulePolicy(
            "bcbs_iosco_late_v1", effectiveDate, knownAt.AddMinutes(30), MarginDirection.Posted,
            ExactDecimal.Parse("0.4"), ExactDecimal.Parse("0.6"), ExactDecimal.Parse("0.50"),
            [new("commodity", "all", ExactDecimal.Parse("0.15"))]);
        var lateReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, latePolicy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [p1], []);
        Refused(() => MarginAssessment.CalculateAsync(new StandardizedScheduleMarginAdapter(latePolicy, MarginResultKind.InternalEstimate), lateReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_knowledge_cutoff");

        // L2: Posted policy refuses Received and Cleared directions; missing asset class refuses.
        var recvReq = new MarginCalculationRequest(Guid.NewGuid(), receivedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, policy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [p1], []);
        var clearedReq = new MarginCalculationRequest(Guid.NewGuid(), clearedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, policy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [p1], []);
        Refused(() => MarginAssessment.CalculateAsync(adapter, recvReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_scope_mismatch");
        Refused(() => MarginAssessment.CalculateAsync(adapter, clearedReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_scope_mismatch");
        var pBadAsset = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_EQ", "EQ-1", "2041-01",
            ExecutionInstrumentKind.ClearedSwap, null, null, "CSA-01", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"),
            notionalAmount: ExactMoney.Parse("1000000", usd), assetClassCode: "equity", maturityBucketCode: "all");
        var badAssetReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, policy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [pBadAsset], []);
        Refused(() => MarginAssessment.CalculateAsync(adapter, badAssetReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_parameter_missing");

        // H4 regression: 18-digit NGR (0.333333333333333333) with NgrWeight=0.6 never throws precision_loss!
        var fineNgrPolicy = new StandardizedSchedulePolicy(
            "bcbs_iosco_fine_ngr_v1", effectiveDate, pubAt, MarginDirection.Posted,
            ExactDecimal.Parse("0.4"), ExactDecimal.Parse("0.6"), ExactDecimal.Parse("0.333333333333333333"),
            [new("commodity", "all", ExactDecimal.Parse("0.15"))]);
        var fineReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.BilateralStandardizedSchedule,
            StandardizedScheduleMarginAdapter.MethodVersion, fineNgrPolicy.Version, MarginPurpose.ActualPortfolio,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [p1], []);
        // GrossIM = 150000 -> NetIM = 150000 * (0.4 + 0.6 * 0.333333333333333333) = 90000.00
        Equal(MarginAssessment.CalculateAsync(new StandardizedScheduleMarginAdapter(fineNgrPolicy, MarginResultKind.InternalEstimate), fineReq, CancellationToken.None).GetAwaiter().GetResult().InitialMargin.ToExactString(), "90000");
    }

    static void CheckCleanRoomIsdaSimm(ReferenceKey usd, ReferenceKey jpy, ReferenceKey legalEntity, ReferenceKey counterparty,
        CashRoundingConvention rounding, CashRoundingConvention jpyRounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        var pubAt = new DateTimeOffset(effectiveDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        // M3: Reject duplicate/reversed inter-bucket correlations and undeclared bucket references.
        Refused(() => new SimmParameterSchedule("BAD", effectiveDate, pubAt,
            [new(SimmRiskClass.Commodity, "B1", ExactDecimal.Parse("20"), ExactDecimal.Parse("0.60"), ExactDecimal.Parse("1000000")),
             new(SimmRiskClass.Commodity, "B2", ExactDecimal.Parse("25"), ExactDecimal.Parse("0.50"), ExactDecimal.Parse("1000000"))],
            [new(SimmRiskClass.Commodity, "B1", "B2", ExactDecimal.Parse("0.25")),
             new(SimmRiskClass.Commodity, "B2", "B1", ExactDecimal.Parse("0.80"))],
            []), "margin_parameter_format");
        Refused(() => new SimmParameterSchedule("BAD2", effectiveDate, pubAt,
            [new(SimmRiskClass.Commodity, "B1", ExactDecimal.Parse("20"), ExactDecimal.Parse("0.60"), ExactDecimal.Parse("1000000"))],
            [new(SimmRiskClass.Commodity, "B1", "B99", ExactDecimal.Parse("0.25"))],
            []), "margin_parameter_format");

        var schedule = new SimmParameterSchedule(
            "SIMM-SYNTH-2040",
            effectiveDate,
            pubAt,
            [new(SimmRiskClass.Commodity, "B1", ExactDecimal.Parse("20"), ExactDecimal.Parse("0.60"), ExactDecimal.Parse("1000000")),
             new(SimmRiskClass.Commodity, "B2", ExactDecimal.Parse("25"), ExactDecimal.Parse("0.50"), ExactDecimal.Parse("1000000")),
             new(SimmRiskClass.InterestRate, "IR1", ExactDecimal.Parse("50"), ExactDecimal.Parse("0.50"), ExactDecimal.Parse("1000000"))],
            [new(SimmRiskClass.Commodity, "B1", "B2", ExactDecimal.Parse("0.25"))],
            [new(SimmRiskClass.Commodity, SimmRiskClass.InterestRate, ExactDecimal.Parse("0.20"))]);

        var adapter = new IsdaSimmMarginAdapter(schedule, MarginResultKind.SyntheticProxy);
        var postedScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-SIMM-POST",
            null, "BILATERAL_SIMM", "2040.1", MarginDirection.Posted, false);
        var posId = Guid.NewGuid();
        var dummyPos = new MarginPositionItem(posId, Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_SWAP", "SWAP-1", "2041-01",
            ExecutionInstrumentKind.ClearedSwap, null, null, "SIMM-NETSET", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));

        var sensitivities = ImmutableArray.Create(
            new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q1", "1Y", null, ExactMoney.Parse("100", usd)),
            new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q2", "1Y", null, ExactMoney.Parse("-50", usd)),
            new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B2", "Q3", "1Y", null, ExactMoney.Parse("40", usd)));

        // Independent oracle: sqrt(2600000 + 1000000 + 2*0.25*1000*1000) = sqrt(4100000) = 2024.845673... -> 2024.85
        var req = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [dummyPos], sensitivities);
        var receipt = MarginAssessment.CalculateAsync(adapter, req, CancellationToken.None).GetAwaiter().GetResult();
        Equal(receipt.InitialMargin.ToExactString(), "2024.85");
        Require(receipt.ResultKind == MarginResultKind.SyntheticProxy, "synthetic SIMM schedule labeled synthetic proxy");

        // Finding 5: GrossPositionMargined = true refuses on bilateral SIMM.
        var grossSimmScope = new MarginAccountScope(legalEntity, null, null, counterparty, "CSA-SIMM-POST",
            null, "BILATERAL_SIMM", "2040.1", MarginDirection.Posted, true);
        var grossSimmReq = new MarginCalculationRequest(Guid.NewGuid(), grossSimmScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos], sensitivities);
        Refused(() => MarginAssessment.CalculateAsync(adapter, grossSimmReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_scope_mismatch");

        // Finding 4: Manifest position with zero sensitivities refuses with margin_position_unmapped rather than falsely claiming coverage.
        var extraPos = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "OTC", "SYN_SWAP", "SWAP-2", "2041-02",
            ExecutionInstrumentKind.ClearedSwap, null, null, "SIMM-NETSET", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        var uncoveredPosReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos, extraPos], sensitivities);
        Refused(() => MarginAssessment.CalculateAsync(adapter, uncoveredPosReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_position_unmapped");

        // Finding 6: Same-day post-cutoff PublishedAtUtc refuses with margin_knowledge_cutoff!
        var lateSimmSchedule = new SimmParameterSchedule("SIMM-LATE", effectiveDate, knownAt.AddMinutes(30),
            [new(SimmRiskClass.Commodity, "B1", ExactDecimal.Parse("20"), ExactDecimal.Parse("0.60"), ExactDecimal.Parse("1000000"))], [], []);
        var lateSimmReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, lateSimmSchedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos], [sensitivities[0]]);
        Refused(() => MarginAssessment.CalculateAsync(new IsdaSimmMarginAdapter(lateSimmSchedule, MarginResultKind.SyntheticProxy), lateSimmReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_knowledge_cutoff");

        // Concentration scaling oracle: |s|=4,000,000 vs threshold=1,000,000 -> CR = 2 -> WS = 160,000,000.
        var concSens = new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q_BIG", "1Y", null, ExactMoney.Parse("4000000", usd));
        var concReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos], [concSens]);
        Equal(MarginAssessment.CalculateAsync(adapter, concReq, CancellationToken.None).GetAwaiter().GetResult().InitialMargin.ToExactString(), "160000000");

        // M4 regression: huge JPY sensitivity (10^13 -> wi > 10^14, wi^2 > 10^28) must NOT overflow LatticeDecimal's 10^24 ceiling!
        var jpySchedule = new SimmParameterSchedule("SIMM-JPY-SYNTH", effectiveDate, pubAt,
            [new(SimmRiskClass.Commodity, "B1", ExactDecimal.Parse("20"), ExactDecimal.Parse("0.50"), ExactDecimal.Parse("10000000000000"))], [], []);
        var jpySens = new MarginSensitivityItem(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q_JPY", "1Y", null, ExactMoney.Parse("10000000000000", jpy));
        var jpyReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, jpySchedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, jpy, jpyRounding, true, [dummyPos], [jpySens]);
        Equal(MarginAssessment.CalculateAsync(new IsdaSimmMarginAdapter(jpySchedule, MarginResultKind.SyntheticProxy), jpyReq, CancellationToken.None).GetAwaiter().GetResult().InitialMargin.ToExactString(), "200000000000000");

        // H2 regressions: Vega/Curvature refused instead of netting against Delta; multi-tenor IR steepener refused instead of cancelling to 0!
        var vegaMixReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos],
            [new(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q1", "1Y", null, ExactMoney.Parse("1000", usd)),
             new(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Vega, "B1", "Q1", "1Y", null, ExactMoney.Parse("-1000", usd))]);
        Refused(() => MarginAssessment.CalculateAsync(adapter, vegaMixReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_policy_unsupported");

        var irSteepenerReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos],
            [new(posId, SimmRiskClass.InterestRate, SimmSensitivityKind.Delta, "IR1", "USD", "2Y", null, ExactMoney.Parse("1000", usd)),
             new(posId, SimmRiskClass.InterestRate, SimmSensitivityKind.Delta, "IR1", "USD", "30Y", null, ExactMoney.Parse("-1000", usd))]);
        Refused(() => MarginAssessment.CalculateAsync(adapter, irSteepenerReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_policy_unsupported");

        // M8: Empty Positions manifest with non-empty sensitivities refuses.
        var emptyPosReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [], sensitivities);
        Refused(() => MarginAssessment.CalculateAsync(adapter, emptyPosReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_request");

        // Disallowed synthetic proxy, missing sensitivities, missing bucket, unknown position all refuse cleanly.
        var disallowedReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, false, [dummyPos], sensitivities);
        Refused(() => MarginAssessment.CalculateAsync(adapter, disallowedReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_proxy_not_permitted");

        var noSensReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos], []);
        Refused(() => MarginAssessment.CalculateAsync(adapter, noSensReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_sensitivities_missing");

        var badBucketReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos],
            [new(posId, SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B99", "Q1", "1Y", null, ExactMoney.Parse("100", usd))]);
        Refused(() => MarginAssessment.CalculateAsync(adapter, badBucketReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_parameter_missing");

        var unmappedPosReq = new MarginCalculationRequest(Guid.NewGuid(), postedScope, MarginMethodFamily.IsdaSimm,
            IsdaSimmMarginAdapter.MethodVersion, schedule.Version, MarginPurpose.HypotheticalWhatIf,
            effectiveDate, valuationAt, knownAt, usd, rounding, true, [dummyPos],
            [new(Guid.NewGuid(), SimmRiskClass.Commodity, SimmSensitivityKind.Delta, "B1", "Q1", "1Y", null, ExactMoney.Parse("100", usd))]);
        Refused(() => MarginAssessment.CalculateAsync(adapter, unmappedPosReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_position_unmapped");
    }

    static void CheckNativeFuturesPvScenarioScan()
    {
        // Independent oracles from native FuturesMarketBinding + RiskEngine.CalculateExact under ±10% quote shocks:
        // CME (lotSize=10, lots +3 and -1 => net +20 units): mark 80 -> 160 XTS; corrected 84 -> 168 XTS (+8 XTS).
        // ICE (lotSize=5, lots -4 and +1 => net -15 units): mark 50 -> 75 XTS; corrected 55 -> 82.5 XTS (+7.5 XTS).
        foreach (var (venue, origMark, corrMark, origIm, corrIm, expectedDownUp) in new[]
        {
            (SyntheticScenarioVenue.Cme, "80", "84", "160", "168", "down-pv=-168, up-pv=168"),
            (SyntheticScenarioVenue.Ice, "50", "55", "75", "82.5", "down-pv=82.5, up-pv=-82.5")
        })
        {
            var orig = SyntheticScenarioMarginDemo.RunAsync(venue, SyntheticScenarioMarginDemo.OriginalCutoffUtc, CancellationToken.None).GetAwaiter().GetResult();
            var beforeCorr = SyntheticScenarioMarginDemo.RunAsync(venue, SyntheticScenarioMarginDemo.CorrectedCutoffUtc.AddTicks(-10), CancellationToken.None).GetAwaiter().GetResult();
            var corr = SyntheticScenarioMarginDemo.RunAsync(venue, SyntheticScenarioMarginDemo.CorrectedCutoffUtc, CancellationToken.None).GetAwaiter().GetResult();
            var replay = SyntheticScenarioMarginDemo.RunAsync(venue, SyntheticScenarioMarginDemo.OriginalCutoffUtc, CancellationToken.None).GetAwaiter().GetResult();

            Equal(orig.Settlement.Price.ToString(), origMark);
            Equal(orig.Receipt.InitialMargin.ToExactString(), origIm);
            Equal(beforeCorr.Settlement.Price.ToString(), origMark);
            Equal(beforeCorr.Receipt.InitialMargin.ToExactString(), origIm);
            Equal(corr.Settlement.Price.ToString(), corrMark);
            Equal(corr.Receipt.InitialMargin.ToExactString(), corrIm);
            Require(corr.Receipt.Components.Last().Explanation.Contains(expectedDownUp, StringComparison.Ordinal),
                $"expected native PV breakdown containing {expectedDownUp}, got {corr.Receipt.Components.Last().Explanation}");
            Require(orig.Receipt.OutputSha256 == replay.Receipt.OutputSha256 && orig.Receipt.OutputSha256 != corr.Receipt.OutputSha256,
                "earlier cutoff replays identically after correction exists");
            Require(corr.Receipt.ResultKind == MarginResultKind.SyntheticProxy && !corr.Receipt.IsOfficialClearingStatement,
                "native scenario scan demo carries SyntheticProxy provenance");

            Refused(() => SyntheticScenarioMarginDemo.RunAsync(venue, SyntheticScenarioMarginDemo.OriginalCutoffUtc.AddMinutes(-1), CancellationToken.None).GetAwaiter().GetResult(),
                "synthetic_settlement_unavailable");
        }

        // Finding 1 regressions: NativeScenarioScanMarginAdapter refuses heterogeneous/unmapped contracts and snapshot-vs-settlement mismatch!
        var cmeDemo = SyntheticScenarioMarginDemo.RunAsync(SyntheticScenarioVenue.Cme, SyntheticScenarioMarginDemo.OriginalCutoffUtc, CancellationToken.None).GetAwaiter().GetResult();
        var refRev = cmeDemo.Request.CalculationCurrency.Revision;
        var defRev = new DefinitionRevision(refRev.CatalogId, Guid.NewGuid());
        var ccy = cmeDemo.Request.CalculationCurrency;
        var qty = new QuantitySpecification(new(refRev, "q"), new(refRev, "c"), new(refRev, "b"), new(refRev, "u"), new(refRev, "d"));
        var quote = new QuoteSpecification(new(refRev, "qt"), QuoteKind.Outright, ccy, qty.Key, ExactDecimal.Parse("1"), ExactDecimal.Parse("0.01"), ExactDecimal.Parse("0.01"), ExactDecimal.Parse("0.01"), ExactDecimal.Parse("1000"));
        var from = new DateOnly(2040, 12, 1);
        var to = new DateOnly(2041, 1, 1);
        var exp = new DateTimeOffset(2040, 11, 30, 20, 0, 0, TimeSpan.Zero);
        var mktCut = SyntheticScenarioMarginDemo.MarketCutUtc;
        var origCut = SyntheticScenarioMarginDemo.OriginalCutoffUtc;
        var fSeries = new FuturesSeriesSpecification(new(refRev, "fs"), qty.Key, ccy, quote.Multiplier, ExactDecimal.Parse("0.01"), new(refRev, "loc"), new(refRev, "prof"), from, to, exp, qty.Key, ExactDecimal.Parse("10"), LotBasis.FixedTotal, mktCut.AddDays(-10), "cash");
        var contract = new MarketContract(new(defRev, Guid.NewGuid()), ContractKind.Future, from, to, exp, fSeries.Key);
        var sKey = new SeriesKey(defRev, Guid.NewGuid());
        var src = new ReferenceKey(refRev, "src");
        var curve = new Curve(new(defRev, "crv"), quote.Key, fSeries.Location, fSeries.DeliveryProfile, new(SettlementKind.FutureSeries, null, null), CurveRule.Direct, [contract.Key], [], ObservationRole.DailySettlement, src, null);
        var inp = new InputKey(sKey, InputUse.Variable);
        var obs1 = new MarketObservation(new(refRev.CatalogId, Guid.NewGuid()), sKey, src, ObservationRole.DailySettlement, PublicationState.Final, mktCut, ExactDecimal.Parse("80"));
        var obs2 = new MarketObservation(new(refRev.CatalogId, Guid.NewGuid()), sKey, src, ObservationRole.DailySettlement, PublicationState.Final, mktCut, ExactDecimal.Parse("84"));
        var snap1 = new MarketSnapshot(Guid.NewGuid(), defRev, mktCut, mktCut, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, [new(inp, obs1)]).WithKnowledge(Guid.NewGuid(), origCut);
        var snap2 = new MarketSnapshot(Guid.NewGuid(), defRev, mktCut, mktCut, InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, [new(inp, obs2)]).WithKnowledge(Guid.NewGuid(), origCut);
        var mdl = new CurveModel(defRev, refRev, [qty], [quote], [contract], [curve], [fSeries], [], [new(sKey, contract.Key, quote.Key, null)]);
        var bnd = new OpenEtrm.MarketData.Trading.FuturesMarketBinding(Guid.NewGuid(), new(curve.Key, contract.Key), contract, fSeries, quote, "cash", OpenEtrm.MarketData.Trading.FuturesMarketBinding.Implementation);
        var fact1 = bnd.Instrument.ResolveSettlementFact(bnd, curve.Key, mdl, snap1, obs1.Key, origCut, mktCut, false);

        // Snapshot pinning obs2 while Settlement is fact1 MUST fail closed at context construction!
        Refused(() => new NativeScenarioScanContext(SyntheticScenarioMarginDemo.BusinessDate, SyntheticScenarioMarginDemo.BusinessDate,
            "v1", mktCut, "NYMEX", "SYN_CME_FUT", "SYN_CME_FUT_204012", "2040-12", mdl, snap2, bnd, inp, fact1, ExactDecimal.Parse("0.10")), "margin_knowledge_cutoff");

        // Heterogeneous contract (Jan 2041 maturity) MUST fail closed with margin_position_unmapped rather than netting against Dec 2040!
        var validCtx = new NativeScenarioScanContext(SyntheticScenarioMarginDemo.BusinessDate, SyntheticScenarioMarginDemo.BusinessDate,
            "v1", mktCut, "NYMEX", "SYN_CME_FUT", "SYN_CME_FUT_204012", "2040-12", mdl, snap1, bnd, inp, fact1, ExactDecimal.Parse("0.10"));
        var validAdapter = new NativeScenarioScanMarginAdapter(validCtx, MarginResultKind.SyntheticProxy);
        var wrongMonthPos = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_CME_FUT", "SYN_CME_FUT_204101", "2041-01",
            ExecutionInstrumentKind.Future, null, null, "SYN_CME_FUT", ExactDecimal.Parse("-3"), ExactDecimal.Parse("0"), ExactDecimal.Parse("3"));
        var heteroReq = new MarginCalculationRequest(Guid.NewGuid(), cmeDemo.Request.Scope, MarginMethodFamily.InternalScenarioScan,
            NativeScenarioScanMarginAdapter.MethodVersion, "v1", MarginPurpose.HypotheticalWhatIf,
            SyntheticScenarioMarginDemo.BusinessDate, mktCut, origCut, ccy, cmeDemo.Request.Rounding, true, [cmeDemo.Request.Positions[0], wrongMonthPos], []);
        Refused(() => MarginAssessment.CalculateAsync(validAdapter, heteroReq, CancellationToken.None).GetAwaiter().GetResult(), "margin_position_unmapped");
    }

    static void CheckRegistryNoSilentFallback(ReferenceKey usd, ReferenceKey legalEntity,
        CashRoundingConvention rounding, DateOnly effectiveDate, DateTimeOffset valuationAt, DateTimeOffset knownAt)
    {
        // L3: External adapter descriptor must declare RequiresExternalEntitlement = true.
        Refused(() => new MarginAdapterDescriptor("bad_ext", MarginMethodFamily.CmeSpan2, "1.0",
            [MarginResultKind.ExternalMethodologyCalculation], true, requiresExternalEntitlement: false, "Missing entitlement flag."),
            "margin_adapter_descriptor");

        var failingOfficial = new AlwaysFailOfficialAdapter();
        var syntheticProxy = new DummySyntheticAdapter();
        var registry = new MarginAdapterRegistry([failingOfficial, syntheticProxy]);

        var scope = new MarginAccountScope(legalEntity, "CME_CLEARING", "FCM-01", null, "ACCT-01",
            ClearingAccountClass.CustomerSegregated, "ENERGY", "2040.1", MarginDirection.ClearedAccountRequirement, false);
        var pos = new MarginPositionItem(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "NYMEX", "SYN_NG", "SYN_NG_204011", "2040-11",
            ExecutionInstrumentKind.Future, null, null, "SYN_NG", ExactDecimal.Parse("1"), ExactDecimal.Parse("1"), ExactDecimal.Parse("0"));
        var req = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2, "cme_span2_api_v1", "2040.1",
            MarginPurpose.ActualPortfolio, effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: true, [pos], []);

        // Asking for the official adapter MUST propagate its refusal; it must NEVER silently fall back to the registered synthetic proxy!
        Refused(() => registry.CalculateAsync("official_span2", req, CancellationToken.None).GetAwaiter().GetResult(), "margin_entitlement");
        Refused(() => registry.CalculateAsync("unknown_adapter", req, CancellationToken.None).GetAwaiter().GetResult(), "margin_adapter_not_found");

        // Only explicitly selecting the synthetic adapter invokes it, and centralized MarginAssessment checks inputSha256 & provenance.
        var proxyResult = registry.CalculateAsync("synthetic_span2", req, CancellationToken.None).GetAwaiter().GetResult();
        Require(proxyResult.ResultKind == MarginResultKind.SyntheticProxy, "explicitly selected synthetic adapter runs with synthetic provenance");

        // L3: Centralized MarginAssessment refuses synthetic provenance when request.AllowSyntheticProxy == false even if adapter forgot to check!
        var reqNoSynth = new MarginCalculationRequest(Guid.NewGuid(), scope, MarginMethodFamily.CmeSpan2, "cme_span2_api_v1", "2040.1",
            MarginPurpose.ActualPortfolio, effectiveDate, valuationAt, knownAt, usd, rounding, allowSyntheticProxy: false, [pos], []);
        Refused(() => registry.CalculateAsync("synthetic_span2", reqNoSynth, CancellationToken.None).GetAwaiter().GetResult(), "margin_proxy_not_permitted");
    }

    sealed class AlwaysFailOfficialAdapter : IMarginMethodologyAdapter
    {
        public MarginAdapterDescriptor Descriptor { get; } = new("official_span2", MarginMethodFamily.CmeSpan2, "cme_span2_api_v1",
            [MarginResultKind.ExternalMethodologyCalculation], true, true, "Official endpoint stub.");
        public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct) =>
            throw new MarketDataException("margin_entitlement", "Licensed entitlement is missing.");
    }

    sealed class DummySyntheticAdapter : IMarginMethodologyAdapter
    {
        public MarginAdapterDescriptor Descriptor { get; } = new("synthetic_span2", MarginMethodFamily.CmeSpan2, "cme_span2_api_v1",
            [MarginResultKind.SyntheticProxy], true, false, "Synthetic proxy stub.");
        public Task<MarginAssessmentReceipt> CalculateAsync(MarginCalculationRequest request, CancellationToken ct)
        {
            var zero = ExactMoney.Parse("0", request.CalculationCurrency);
            return Task.FromResult(new MarginAssessmentReceipt(request.RequestId, Descriptor.AdapterId, request.MethodFamily,
                request.MethodVersion, request.ParameterSetVersion, "synthetic-1", MarginResultKind.SyntheticProxy, request.Purpose,
                request.Scope, request.EffectiveDate, request.EffectiveDate, request.ValuationAtUtc, request.KnowledgeCutoffUtc,
                request.CalculationCurrency, zero, zero, null, zero, [], [], [.. request.Positions.Select(p => p.PositionId)],
                request.ComputeInputSha256(), new string('b', 64), [], false));
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Equal(string actual, string expected)
    {
        if (actual != expected) throw new Exception($"Expected {expected}, got {actual}");
    }

    static void Refused(Action action, string expectedCode)
    {
        try { action(); }
        catch (MarketDataException e) when (e.Code == expectedCode) { return; }
        throw new Exception($"Expected MarketDataException({expectedCode})");
    }
}
