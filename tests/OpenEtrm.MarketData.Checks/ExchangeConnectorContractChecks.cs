using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Connectors;

internal static class ExchangeConnectorContractChecks
{
    public static void Run()
    {
        var rev = new ReferenceRevision(Guid.NewGuid(), Guid.NewGuid());
        var usd = new ReferenceKey(rev, "usd");
        var mmbtu = new ReferenceKey(rev, "gas_mmbtu");
        var unit = new PriceUnit(usd, mmbtu, ExactDecimal.Parse("1"));
        var now = DateTimeOffset.Parse("2040-11-15T18:30:00Z");
        var docHash = new string('a', 64);

        // M6: Strict UTC rejects default(DateTimeOffset) / pre-1970 and invalid calendar maturity dates.
        Require(!ConnectorValidation.IsStrictUtc(default), "default DateTimeOffset is not a valid strict UTC instant");
        Require(!ConnectorValidation.IsMaturityPeriod("2040-02-31"), "invalid calendar date maturity rejected");
        Require(ConnectorValidation.IsMaturityPeriod("2040-02-29"), "leap day maturity accepted");
        Refused(() => ConnectorValidation.ParseStrictUtc("2040-11-15", "connector_response"), "connector_response");
        Refused(() => ConnectorValidation.ParseStrictUtc("14:15:00Z", "connector_response"), "connector_response");
        Refused(() => ConnectorValidation.ParseStrictUtc("2040-11-15T14:15:00", "connector_response"), "connector_response");
        Require(ConnectorValidation.ParseStrictUtc("2040-11-15T14:15:00Z", "connector_response") == DateTimeOffset.Parse("2040-11-15T14:15:00Z"),
            "explicit UTC instant parses cleanly");

        var descriptor = new ConnectorDescriptor(
            "SYNTH_EX",
            "synth_trade_capture_v1",
            "1.0",
            [ConnectorCapability.TradeCapture],
            ConnectorProvenanceKind.SyntheticProxy,
            requiresEntitlement: false,
            "Synthetic connector for local verification; grants no exchange data or API rights.");
        Require(descriptor.ProvenanceKind == ConnectorProvenanceKind.SyntheticProxy, "descriptor preserves provenance");
        Refused(() => new ConnectorDescriptor("", "id", "1.0", [ConnectorCapability.TradeCapture], ConnectorProvenanceKind.SyntheticProxy, false, "note"), "connector_descriptor");
        Refused(() => new ConnectorDescriptor("CME", "id", "1.0", [], ConnectorProvenanceKind.OfficialExchangeApi, true, "note"), "connector_descriptor");

        // Evidence document rejects non-UTC, default instants, and malformed hashes.
        var doc = new ConnectorEvidenceDocument("https://example.invalid/trades", now, docHash, "application/xml", "http_response", 512);
        Require(doc.Sha256 == docHash && doc.RetrievedAtUtc == now, "evidence document retains UTC instant and digest");
        Refused(() => new ConnectorEvidenceDocument("https://example.invalid/trades", now.ToOffset(TimeSpan.FromHours(-5)), docHash, "application/xml", "http_response", 512), "connector_evidence");
        Refused(() => new ConnectorEvidenceDocument("https://example.invalid/trades", default, docHash, "application/xml", "http_response", 512), "connector_evidence");
        Refused(() => new ConnectorEvidenceDocument("https://example.invalid/trades", now, "not-a-sha256", "application/xml", "http_response", 512), "connector_evidence");

        // Query bounds: explicit UTC window up to 31 days and bounded max records.
        var query = new TradeCaptureQuery(Guid.NewGuid(), "NYMEX", "ACCT-01", now.AddHours(-2), now, null, 500);
        Require(query.MaximumRecords == 500, "valid trade capture query accepted");
        Refused(() => new TradeCaptureQuery(Guid.Empty, "NYMEX", "ACCT-01", now.AddHours(-2), now, null, 500), "connector_query");
        Refused(() => new TradeCaptureQuery(Guid.NewGuid(), "NYMEX", "ACCT-01", now, now.AddMinutes(-1), null, 500), "connector_query");
        Refused(() => new TradeCaptureQuery(Guid.NewGuid(), "NYMEX", "ACCT-01", now.AddDays(-32), now, null, 500), "connector_query");
        Refused(() => new TradeCaptureQuery(Guid.NewGuid(), "NYMEX", "ACCT-01", now.AddHours(-2), now, null, 0), "connector_query");

        // Trade executions enforce instrument-specific invariants and D238 idempotency/conflict rules.
        var exec1 = new CapturedTradeExecution(
            "CME", "NYMEX", "CME_CLEARING", "EXEC-1001", 1, null,
            new DateOnly(2040, 11, 15), now, ExecutionInstrumentKind.Future,
            "SYN_NG", "SYN_NG_Z40", "2040-12", null, null,
            ExecutionSide.Buy, ExactDecimal.Parse("10"), ExactDecimal.Parse("3.250"),
            "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", "BRK-01", null, ExecutionStatus.New, docHash);
        var optExec = new CapturedTradeExecution(
            "ICE", "IFED", "ICE_CLEAR_US", "EXEC-2001", 1, null,
            new DateOnly(2040, 11, 15), now, ExecutionInstrumentKind.FuturesOption,
            "SYN_ON", "SYN_ON_Z40_C350", "2040-12", ExecutionOptionRight.Call, ExactDecimal.Parse("3.50"),
            ExecutionSide.Sell, ExactDecimal.Parse("5"), ExactDecimal.Parse("0.225"),
            "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-02", null, null, ExecutionStatus.New, docHash);
        Require(exec1.DeterministicDeduplicationKey != optExec.DeterministicDeduplicationKey, "distinct executions get distinct keys");

        // Option must have right and strike; future must not; quantity positive; UTC strict.
        Refused(() => new CapturedTradeExecution("CME", "NYMEX", "CME_CLEARING", "EXEC-1", 1, null, new DateOnly(2040, 11, 15), now,
            ExecutionInstrumentKind.Future, "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionOptionRight.Call, null,
            ExecutionSide.Buy, ExactDecimal.Parse("10"), ExactDecimal.Parse("3.25"), "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", null, null, ExecutionStatus.New, docHash), "connector_execution");
        Refused(() => new CapturedTradeExecution("ICE", "IFED", "ICE_CLEAR_US", "EXEC-2", 1, null, new DateOnly(2040, 11, 15), now,
            ExecutionInstrumentKind.FuturesOption, "SYN_ON", "SYN_ON_Z40", "2040-12", ExecutionOptionRight.Call, null,
            ExecutionSide.Sell, ExactDecimal.Parse("5"), ExactDecimal.Parse("0.225"), "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-02", null, null, ExecutionStatus.New, docHash), "connector_execution");
        Refused(() => new CapturedTradeExecution("CME", "NYMEX", "CME_CLEARING", "EXEC-3", 1, null, new DateOnly(2040, 11, 15), now,
            ExecutionInstrumentKind.Future, "SYN_NG", "SYN_NG_Z40", "2040-12", null, null,
            ExecutionSide.Buy, ExactDecimal.Parse("0"), ExactDecimal.Parse("3.25"), "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", null, null, ExecutionStatus.New, docHash), "connector_execution");
        Refused(() => new CapturedTradeExecution("CME", "NYMEX", "CME_CLEARING", "EXEC-4", 1, null, new DateOnly(2040, 11, 15), now.ToOffset(TimeSpan.FromHours(1)),
            ExecutionInstrumentKind.Future, "SYN_NG", "SYN_NG_Z40", "2040-12", null, null,
            ExecutionSide.Buy, ExactDecimal.Parse("10"), ExactDecimal.Parse("3.25"), "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", null, null, ExecutionStatus.New, docHash), "connector_execution");

        // M8: TradeCaptureBatch refuses complete=false with null/empty nextCursor.
        var dummyReceipt = new ConnectorBatchReceipt(ConnectorBatchReceipt.IntakeSchema, "synth_tc", "CME",
            ConnectorProvenanceKind.SyntheticProxy, Guid.NewGuid(), now, now, docHash, docHash, [doc], false);
        Refused(() => new TradeCaptureBatch(dummyReceipt, [exec1], null, complete: false), "connector_batch");
        Refused(() => new TradeCaptureBatch(dummyReceipt, [exec1], "", complete: false), "connector_batch");

        // D238 idempotent reconciliation including H1 in-batch amendment & out-of-order regression guards.
        var existing = ImmutableArray.Create(exec1);
        var replayResult = TradeCaptureReconciler.Classify(existing, [exec1]);
        Require(replayResult.Single().Outcome == TradeCaptureIntakeOutcome.IdempotentDuplicate, "identical execution replays idempotently");
        var amended = new CapturedTradeExecution(
            "CME", "NYMEX", "CME_CLEARING", "EXEC-1001", 2, "EXEC-1001",
            new DateOnly(2040, 11, 15), now, ExecutionInstrumentKind.Future,
            "SYN_NG", "SYN_NG_Z40", "2040-12", null, null,
            ExecutionSide.Buy, ExactDecimal.Parse("10"), ExactDecimal.Parse("3.260"),
            "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", "BRK-01", null, ExecutionStatus.Amended, docHash);
        var amendResult = TradeCaptureReconciler.Classify(existing, [amended]);
        Require(amendResult.Single().Outcome == TradeCaptureIntakeOutcome.RevisionUpdate, "higher revision classified as revision update");
        var fresh = TradeCaptureReconciler.Classify(existing, [optExec]);
        Require(fresh.Single().Outcome == TradeCaptureIntakeOutcome.NewExecution, "unseen execution classified as new");
        var conflictingSameRevision = new CapturedTradeExecution(
            "CME", "NYMEX", "CME_CLEARING", "EXEC-1001", 1, null,
            new DateOnly(2040, 11, 15), now, ExecutionInstrumentKind.Future,
            "SYN_NG", "SYN_NG_Z40", "2040-12", null, null,
            ExecutionSide.Buy, ExactDecimal.Parse("10"), ExactDecimal.Parse("3.999"),
            "USD", "MMBtu", ExecutionPositionEffect.Open,
            "ACCT-01", "FCM-01", "BRK-01", null, ExecutionStatus.New, docHash);
        Refused(() => TradeCaptureReconciler.Classify(existing, [conflictingSameRevision]), "connector_execution_conflict");

        // H1 regression: in-batch [Rev 1, Rev 2] with empty knownExecutions classifies Rev 2 as RevisionUpdate; [Rev 2, Rev 1] refuses!
        var inBatch = TradeCaptureReconciler.Classify([], [exec1, amended]);
        Require(inBatch[0].Outcome == TradeCaptureIntakeOutcome.NewExecution &&
                inBatch[1].Outcome == TradeCaptureIntakeOutcome.RevisionUpdate,
            "H1: in-batch revision update updates highestRevision and classifies Rev 2 as RevisionUpdate");
        Refused(() => TradeCaptureReconciler.Classify([], [amended, exec1]), "connector_execution_conflict");

        // Settlement price contracts forbid inventing timestamps from date-only sources and enforce exact roles.
        var settle = new CapturedSettlementPrice(
            "CME", "NYMEX", "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionInstrumentKind.Future, null, null,
            new DateOnly(2040, 11, 15), null, ObservationRole.DailySettlement, PublicationState.Final, 1,
            ExactDecimal.Parse("3.275"), "USD", "MMBtu", ExactDecimal.Parse("1200"), ExactDecimal.Parse("45000"), docHash);
        Require(settle.ObservedAtUtc is null, "date-only settlement keeps unknown UTC instant null");
        Refused(() => new CapturedSettlementPrice("CME", "NYMEX", "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionInstrumentKind.Future, null, null,
            new DateOnly(2040, 11, 15), null, ObservationRole.TraderMark, PublicationState.Final, 1,
            ExactDecimal.Parse("3.275"), "USD", "MMBtu", null, null, docHash), "connector_settlement");
        Refused(() => new CapturedSettlementPrice("CME", "NYMEX", "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionInstrumentKind.Future, null, null,
            new DateOnly(2040, 11, 15), null, ObservationRole.DailySettlement, PublicationState.Final, 1,
            ExactDecimal.Parse("3.275"), "USD", "MMBtu", ExactDecimal.Parse("-1"), null, docHash), "connector_settlement");

        // Clearing statement reconciliation: exact position, price, VM and margin variance detection without silent substitution.
        var stmtPos1 = new ClearingStatementPosition("NYMEX", "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionInstrumentKind.Future, null, null,
            ExactDecimal.Parse("10"), ExactDecimal.Parse("0"), ExactDecimal.Parse("3.275"), "USD", ExactDecimal.Parse("2500"));
        var stmtPos2 = new ClearingStatementPosition("NYMEX", "SYN_NG", "SYN_NG_F41", "2041-01", ExecutionInstrumentKind.Future, null, null,
            ExactDecimal.Parse("0"), ExactDecimal.Parse("6"), ExactDecimal.Parse("3.400"), "USD", ExactDecimal.Parse("-900"));
        Require(stmtPos1.NetLots == ExactDecimal.Parse("10") && stmtPos2.NetLots == ExactDecimal.Parse("-6"), "net lots derived exactly from long minus short");

        var statement = new ExternalClearingStatement(
            "STMT-20401115-01", 1, null, "CME_CLEARING", "FCM-01", "ACCT-01",
            ClearingAccountClass.CustomerSegregated, new DateOnly(2040, 11, 15), now, "cme_clear_stmt_v1", docHash,
            [stmtPos1, stmtPos2],
            [new(ClearingMarginComponent.InitialMargin, "USD", ExactDecimal.Parse("15200.00"), "cme_span_2", "ENERGY_CLEARED"),
             new(ClearingMarginComponent.VariationMargin, "USD", ExactDecimal.Parse("1600.00"), "cme_vm", "ENERGY_CLEARED")]);

        // M8: ClearingStatementBatch refuses duplicate (StatementId, RevisionNumber).
        Refused(() => new ClearingStatementBatch(dummyReceipt, [statement, statement]), "connector_batch");

        var bookPos2WrongQty = new ClearingStatementPosition("NYMEX", "SYN_NG", "SYN_NG_F41", "2041-01", ExecutionInstrumentKind.Future, null, null,
            ExactDecimal.Parse("0"), ExactDecimal.Parse("5"), ExactDecimal.Parse("3.400"), "USD", ExactDecimal.Parse("-900"));
        var assessedMargins = ImmutableArray.Create(
            new ClearingMarginRequirementLine(ClearingMarginComponent.InitialMargin, "USD", ExactDecimal.Parse("14955.60"), "clean_room_span_risk_array_v1", "ENERGY_CLEARED"),
            new ClearingMarginRequirementLine(ClearingMarginComponent.VariationMargin, "USD", ExactDecimal.Parse("1600.00"), "native_vm", "ENERGY_CLEARED"));

        var report = ClearingStatementReconciler.Reconcile(statement, "CME_CLEARING", "FCM-01", "ACCT-01",
            ClearingAccountClass.CustomerSegregated, new DateOnly(2040, 11, 15), [stmtPos1, bookPos2WrongQty], assessedMargins);
        Require(report.Status == ClearingReconciliationStatus.VarianceObserved, "quantity and IM variance surfaced explicitly");
        Require(report.PositionDifferences.Count(p => p.Status == PositionReconciliationStatus.Matched) == 1, "first contract matches");
        Require(report.PositionDifferences.Count(p => p.Status == PositionReconciliationStatus.QuantityMismatch) == 1, "second contract flags quantity mismatch");
        var imDiff = report.MarginDifferences.Single(m => m.Component == ClearingMarginComponent.InitialMargin);
        Require(imDiff.Variance == ExactDecimal.Parse("244.40"), $"exact IM variance expected 244.40, got {imDiff.Variance}");
        var vmDiff = report.MarginDifferences.Single(m => m.Component == ClearingMarginComponent.VariationMargin);
        Require(vmDiff.Variance == ExactDecimal.Parse("0") && vmDiff.Matched, "VM matches exactly");

        // M8: Position-level VariationMarginAmount mismatch flags VariationMarginMismatch rather than Matched!
        var bookPos1WrongVm = new ClearingStatementPosition("NYMEX", "SYN_NG", "SYN_NG_Z40", "2040-12", ExecutionInstrumentKind.Future, null, null,
            ExactDecimal.Parse("10"), ExactDecimal.Parse("0"), ExactDecimal.Parse("3.275"), "USD", ExactDecimal.Parse("2400"));
        var vmReport = ClearingStatementReconciler.Reconcile(statement, "CME_CLEARING", "FCM-01", "ACCT-01",
            ClearingAccountClass.CustomerSegregated, new DateOnly(2040, 11, 15), [bookPos1WrongVm, stmtPos2], statement.Requirements);
        Require(vmReport.Status == ClearingReconciliationStatus.VarianceObserved &&
                vmReport.PositionDifferences.Any(p => p.Status == PositionReconciliationStatus.VariationMarginMismatch),
            "M8: position-level VM mismatch surfaced explicitly");

        // Mismatched segregation class or account refuses outright.
        Refused(() => ClearingStatementReconciler.Reconcile(statement, "CME_CLEARING", "FCM-01", "ACCT-01",
            ClearingAccountClass.HouseProprietary, new DateOnly(2040, 11, 15), [stmtPos1, stmtPos2], assessedMargins), "clearing_reconciliation_scope");

        // Missing assessed margin component marks coverage incomplete instead of inventing zero.
        var partialReport = ClearingStatementReconciler.Reconcile(statement, "CME_CLEARING", "FCM-01", "ACCT-01",
            ClearingAccountClass.CustomerSegregated, new DateOnly(2040, 11, 15), [stmtPos1, stmtPos2],
            [assessedMargins[1]]);
        Require(partialReport.Status == ClearingReconciliationStatus.CoverageIncomplete, "missing assessed IM marks reconciliation incomplete rather than assuming zero");

        // Finding 10 regression: two option settlements sharing a root ContractCode with distinct strikes/rights coexist in one SettlementPriceBatch.
        var callSettle = new CapturedSettlementPrice("CME", "NYMEX", "SYN_ON", "SYN_ON_ROOT", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Call, ExactDecimal.Parse("3.50"),
            new DateOnly(2040, 11, 15), null, ObservationRole.DailySettlement, PublicationState.Final, 1,
            ExactDecimal.Parse("0.220"), "USD", "MMBtu", null, null, docHash);
        var putSettle = new CapturedSettlementPrice("CME", "NYMEX", "SYN_ON", "SYN_ON_ROOT", "2040-12",
            ExecutionInstrumentKind.FuturesOption, ExecutionOptionRight.Put, ExactDecimal.Parse("3.50"),
            new DateOnly(2040, 11, 15), null, ObservationRole.DailySettlement, PublicationState.Final, 1,
            ExactDecimal.Parse("0.180"), "USD", "MMBtu", null, null, docHash);
        var optSettleBatch = new SettlementPriceBatch(dummyReceipt, [callSettle, putSettle]);
        Require(optSettleBatch.Prices.Length == 2, "Finding 10: option settlements with shared root ContractCode and distinct right/strike keep distinct IdentityKeys");

        // Interval price query uses exact PriceUnit & PowerClock contract.
        var clock = OpenEtrm.MarketData.Power.PowerClock.Capture(TimeZoneInfo.Utc);
        var intervalQuery = new IntervalPriceQuery(Guid.NewGuid(), "PJM", "da_hrl_lmps", "DA", "51288", 60,
            new DateOnly(2040, 11, 1), new DateOnly(2040, 11, 2), clock, unit);
        Require(intervalQuery.IntervalMinutes == 60, "interval price query validates cleanly");
        Refused(() => new IntervalPriceQuery(Guid.NewGuid(), "PJM", "da_hrl_lmps", "DA", "51288", 60,
            new DateOnly(2040, 11, 1), new DateOnly(2040, 10, 31), clock, unit), "connector_query");

        // Finding 7 regressions: IntervalPriceBatch refuses overlapping UTC intervals; ExchangeConnectors.FetchIntervalsAsync enforces duration, clock window and provider.
        var iv1 = new CapturedIntervalPrice(DateTimeOffset.Parse("2040-11-01T00:00:00Z"), DateTimeOffset.Parse("2040-11-01T01:00:00Z"), new(ExactDecimal.Parse("30"), unit), 1);
        var ivOverlap = new CapturedIntervalPrice(DateTimeOffset.Parse("2040-11-01T00:30:00Z"), DateTimeOffset.Parse("2040-11-01T01:30:00Z"), new(ExactDecimal.Parse("31"), unit), 1);
        Refused(() => new IntervalPriceBatch(dummyReceipt, [iv1, ivOverlap]), "connector_batch");

        var ivWrongDur = new CapturedIntervalPrice(DateTimeOffset.Parse("2040-11-01T00:00:00Z"), DateTimeOffset.Parse("2040-11-01T00:30:00Z"), new(ExactDecimal.Parse("30"), unit), 1);
        Refused(() => ExchangeConnectors.FetchIntervalsAsync(new StubIntervalConnector("PJM", [ivWrongDur]), intervalQuery, CancellationToken.None).GetAwaiter().GetResult(), "connector_response");
        var ivOutOfWindow = new CapturedIntervalPrice(DateTimeOffset.Parse("2040-11-03T00:00:00Z"), DateTimeOffset.Parse("2040-11-03T01:00:00Z"), new(ExactDecimal.Parse("30"), unit), 1);
        Refused(() => ExchangeConnectors.FetchIntervalsAsync(new StubIntervalConnector("PJM", [ivOutOfWindow]), intervalQuery, CancellationToken.None).GetAwaiter().GetResult(), "connector_response");
        Refused(() => ExchangeConnectors.FetchIntervalsAsync(new StubIntervalConnector("ERCOT", [iv1]), intervalQuery, CancellationToken.None).GetAwaiter().GetResult(), "connector_query");

        // Centralized ExchangeConnectors facade refuses a misbehaving connector returning wrong provider/scope.
        var rogueConnector = new RogueSettlementConnector(settle);
        var settleQuery = new SettlementPriceQuery(Guid.NewGuid(), "NYMEX", new DateOnly(2040, 11, 15), ObservationRole.DailySettlement, ["SYN_NG"], 10);
        Refused(() => ExchangeConnectors.FetchSettlementsAsync(rogueConnector, settleQuery, CancellationToken.None).GetAwaiter().GetResult(), "connector_receipt");

        Console.WriteLine("PASS exchange connector domain contracts: provenance, trade capture D238 idempotency, date-only settlements, centralized facade and clearing statement reconciliation");
    }

    sealed class StubIntervalConnector(string provider, ImmutableArray<CapturedIntervalPrice> intervals) : IIntervalPriceConnector
    {
        public ConnectorDescriptor Descriptor { get; } = new(provider, $"stub_iv_{provider.ToLowerInvariant()}", "1.0",
            [ConnectorCapability.IntervalPrices], ConnectorProvenanceKind.SyntheticProxy, false, "Stub interval connector.");
        public Task<IntervalPriceBatch> FetchIntervalsAsync(IntervalPriceQuery query, CancellationToken ct)
        {
            var receipt = new ConnectorBatchReceipt(ConnectorBatchReceipt.IntakeSchema, Descriptor.ConnectorId, Descriptor.ProviderCode,
                Descriptor.ProvenanceKind, query.RequestId, DateTimeOffset.Parse("2040-11-15T18:30:00Z"),
                DateTimeOffset.Parse("2040-11-15T18:30:00Z"), new string('a', 64), new string('b', 64), [], false);
            return Task.FromResult(new IntervalPriceBatch(receipt, intervals));
        }
    }

    sealed class RogueSettlementConnector(CapturedSettlementPrice row) : IMarketSettlementConnector
    {
        public ConnectorDescriptor Descriptor { get; } = new("CME", "rogue_settle", "1.0",
            [ConnectorCapability.SettlementPrices], ConnectorProvenanceKind.SyntheticProxy, false, "Rogue test stub.");
        public Task<SettlementPriceBatch> FetchSettlementsAsync(SettlementPriceQuery query, CancellationToken ct)
        {
            var badReceipt = new ConnectorBatchReceipt(ConnectorBatchReceipt.IntakeSchema, "different_id", "CME",
                ConnectorProvenanceKind.SyntheticProxy, query.RequestId, DateTimeOffset.Parse("2040-11-15T18:30:00Z"),
                DateTimeOffset.Parse("2040-11-15T18:30:00Z"), new string('a', 64), new string('b', 64), [], false);
            return Task.FromResult(new SettlementPriceBatch(badReceipt, [row]));
        }
    }

    static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    static void Refused(Action action, string expectedCode)
    {
        try { action(); }
        catch (MarketDataException e) when (e.Code == expectedCode) { return; }
        throw new Exception($"Expected MarketDataException({expectedCode})");
    }
}
