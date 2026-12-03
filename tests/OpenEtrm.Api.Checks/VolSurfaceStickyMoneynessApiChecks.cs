using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.CustomCurves;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

// Increment 3 (D520) API-layer contract checks without a database:
// - VolSurfaceDefinitionStore.NormalizeSave accepts null, model_continuation_v1, and refuse transportWingRule and rejects invalid values,
// - VolSurfaceStore.Encode/DecodeContent echo transportWingRule and preserve pre-0473 deserialization,
// - VolSurfaceBindingStore.RefusalCode / Refusal cover all vol_dynamics_* codes,
// - PortfolioRiskRequest wire round-trip omits null volatilityDynamics for pre-0473 compatibility and preserves explicit values,
// - PortfolioJointRisk.Resolve validates curve-only and multi-partition sticky-moneyness samples against the stressed parent before queueing,
// - TradingPnlReport.Admit enforces explicit volatilityDynamics + vol_surface_bound_v1 + opening_central_greeks_with_volatility_v1 pairing,
// - PnlEndpointReceipt retains VolSurfaceBindings when present and omits when null.
internal static class VolSurfaceStickyMoneynessApiChecks
{
    private static readonly Guid Catalog = Guid.Parse("00000000-0000-0000-0000-00000000d520");
    private static readonly Guid RefCatalog = Guid.Parse("00000000-0000-0000-0000-00000000d521");
    private static readonly Guid RefRevision = Guid.Parse("00000000-0000-0000-0000-00000000d522");
    private static readonly DateTimeOffset OpenAt = DateTimeOffset.Parse("2026-10-15T21:00:00Z", CultureInfo.InvariantCulture);
    private static readonly DateTimeOffset CloseAt = DateTimeOffset.Parse("2026-10-16T21:00:00Z", CultureInfo.InvariantCulture);

    internal static void Run()
    {
        DefinitionTransportWingRule();
        StoredSurfaceDefinitionRefParity();
        RefusalMappings();
        PortfolioRiskWireContract();
        JointCurveOnlyAndMixedPartitionAdmission();
        TradingPnlAdmissionAndReceipts();
        Console.WriteLine("Vol surface sticky moneyness API checks passed.");
    }

    private static void StoredSurfaceDefinitionRefParity()
    {
        var defId = Guid.NewGuid();
        var withWing = new VolSurfaceResult(VolModels.QuadraticLogMoneyness, [], [], [])
        {
            SurfaceDefinition = new SurfaceDefinitionRef(defId, 1, "nymex_on_default", "NYMEX Natural Gas Option Surface", VolTransportWingRules.ModelContinuation),
        };
        var withWingNode = System.Text.Json.Nodes.JsonNode.Parse(VolSurfaceStore.Encode(withWing))!.AsObject();
        var defObj = withWingNode["surfaceDefinition"]!.AsObject();
        if (defObj["transportWingRule"]?.GetValue<string>() != VolTransportWingRules.ModelContinuation)
            throw new Exception($"Stored surfaceDefinition must echo transportWingRule: {defObj.ToJsonString()}");
        var decodedWing = VolSurfaceStore.DecodeContent(withWingNode);
        if (decodedWing.SurfaceDefinition?.TransportWingRule != VolTransportWingRules.ModelContinuation)
            throw new Exception($"Decoded surfaceDefinition lost transportWingRule: {decodedWing.SurfaceDefinition}");

        var nullWing = withWing with
        {
            SurfaceDefinition = new SurfaceDefinitionRef(defId, 1, "on_pre_0473", "ON Pre 0473", null),
        };
        var nullWingNode = System.Text.Json.Nodes.JsonNode.Parse(VolSurfaceStore.Encode(nullWing))!.AsObject();
        if (!nullWingNode["surfaceDefinition"]!.AsObject().ContainsKey("transportWingRule") ||
            nullWingNode["surfaceDefinition"]!["transportWingRule"] is not null)
            throw new Exception($"Stored null-wing surfaceDefinition must emit explicit null transportWingRule matching SQL: {nullWingNode["surfaceDefinition"]}");

        // Pre-0473 stored surface JSON omitting transportWingRule must still deserialize cleanly under RespectRequiredConstructorParameters.
        nullWingNode["surfaceDefinition"]!.AsObject().Remove("transportWingRule");
        var decodedPre0473 = VolSurfaceStore.DecodeContent(nullWingNode);
        if (decodedPre0473.SurfaceDefinition?.Id != defId || decodedPre0473.SurfaceDefinition?.TransportWingRule is not null)
            throw new Exception($"Pre-0473 stored surfaceDefinition without transportWingRule failed to deserialize cleanly: {decodedPre0473.SurfaceDefinition}");

        Console.WriteLine("PASS VolSurfaceStore.Encode/DecodeContent echo transportWingRule and keep pre-0473 stored surfaces readable");
    }

    private static void DefinitionTransportWingRule()
    {
        var product = new VolSurfaceProductRef(RefCatalog, RefRevision, "nymex_on");
        VolSurfaceDefinitionSaveRequest Make(string? wingRule) =>
            new(Guid.NewGuid(), new VolSurfaceDefinitionTerms("on_sm", "ON Sticky Moneyness", product,
                VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein, wingRule));

        var omitted = VolSurfaceDefinitionStore.NormalizeSave(Make(null));
        if (omitted.Definition.TransportWingRule is not null)
            throw new Exception($"Omitted transportWingRule must stay null without silent default, got {omitted.Definition.TransportWingRule}.");
        var omittedJson = JsonSerializer.Serialize(omitted, VolSurfaceDefinitionStore.Json);
        if (omittedJson.Contains("transportWingRule", StringComparison.Ordinal))
            throw new Exception($"Null transportWingRule must be omitted from JSON for D238 compatibility: {omittedJson}");

        var cont = VolSurfaceDefinitionStore.NormalizeSave(Make(VolTransportWingRules.ModelContinuation));
        var refuse = VolSurfaceDefinitionStore.NormalizeSave(Make(VolTransportWingRules.Refuse));
        if (cont.Definition.TransportWingRule != VolTransportWingRules.ModelContinuation ||
            refuse.Definition.TransportWingRule != VolTransportWingRules.Refuse)
            throw new Exception("Explicit transportWingRule values did not normalize cleanly.");

        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizeSave(Make("flat_wing_v1")));
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizeSave(Make("")));
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizeSave(Make("  ")));
        Console.WriteLine("PASS VolSurfaceDefinitionStore validates optional transportWingRule with zero silent default");
    }

    private static void RefusalMappings()
    {
        foreach (var code in new[]
        {
            "vol_dynamics",
            "vol_dynamics_policy",
            "vol_dynamics_wing_rule_missing",
            "vol_dynamics_unfitted",
            "vol_dynamics_wing_refused",
            "vol_dynamics_nonpositive"
        })
        {
            if (!VolSurfaceBindingStore.RefusalCode(code) || string.IsNullOrWhiteSpace(VolSurfaceBindingStore.Refusal(code)))
                throw new Exception($"Missing deterministic refusal mapping for '{code}'.");
        }
        Console.WriteLine("PASS VolSurfaceBindingStore maps all vol_dynamics_* refusal codes cleanly");
    }

    private static void PortfolioRiskWireContract()
    {
        var ctx = new FuturesReadRequest(Guid.NewGuid(), TradingBlotter.Convention, "retained", Guid.NewGuid());
        var policy = new PortfolioValuationPolicy(CurveModel.NumericalPolicy, RiskEngine.ExactNumericalPolicy,
            FuturesRisk.Implementation, SwapStore.Convention, "rate_zero_curve_v1", "log_linear_discount_v1",
            QuoteBump.Convention, "trading_tick", 1, "estimate_until_actual_v1", FuturesOptionValuationPolicy.SurfaceBound);
        var plain = new PortfolioRiskRequest(ctx, [Guid.NewGuid()], [], [], PortfolioRiskPreview.Convention,
            RiskEngine.ExactNumericalPolicy, policy, "holdings", []);
        var plainJson = JsonSerializer.Serialize(plain, RiskJobs.Json);
        if (plainJson.Contains("volatilityDynamics", StringComparison.Ordinal))
            throw new Exception($"Omitted volatilityDynamics must not be serialized for pre-0473 compatibility: {plainJson}");

        var sticky = plain with { VolatilityDynamics = VolSurfaceDynamics.StickyMoneynessModel };
        var stickyJson = JsonSerializer.Serialize(sticky, RiskJobs.Json);
        var roundTrip = JsonSerializer.Deserialize<PortfolioRiskRequest>(stickyJson, RiskJobs.Json)!;
        if (roundTrip.VolatilityDynamics != VolSurfaceDynamics.StickyMoneynessModel)
            throw new Exception($"PortfolioRiskRequest volatilityDynamics round-trip failed: {stickyJson}");

        Console.WriteLine("PASS PortfolioRiskRequest preserves pre-0473 omission and explicit volatilityDynamics round-trip");
    }

    private static void TradingPnlAdmissionAndReceipts()
    {
        var openFrame = new InputFrame(Guid.NewGuid(), "Open", OpenAt, new(2026, 10, 15), [], ImmutableDictionary<string, ImmutableArray<Guid>>.Empty, Guid.NewGuid());
        var closeFrame = new InputFrame(Guid.NewGuid(), "Close", CloseAt, new(2026, 10, 16), [], ImmutableDictionary<string, ImmutableArray<Guid>>.Empty, Guid.NewGuid());
        var openRef = new FuturesReadRequest(openFrame.Id, TradingBlotter.Convention, "retained", openFrame.ContextId);
        var closeRef = new FuturesReadRequest(closeFrame.Id, TradingBlotter.Convention, "retained", closeFrame.ContextId);
        var time = new PnlTimeSelection(TradingPnlReport.Roll, ClockChange.FrozenInputs, null);
        var bump = TradingPnlReport.Offered;
        var bookId = Guid.NewGuid();

        var heldPolicy = PortfolioRiskPreview.AccountingPricingPolicy;
        var surfacePolicy = heldPolicy with { FuturesOptions = FuturesOptionValuationPolicy.SurfaceBound };

        // Legacy request (volatilityDynamics null + OpeningGreeks) admitted cleanly.
        var legacy = new TradingPnlRequest(openRef, closeRef, [bookId], [], null,
            TradingPnlAccounting.Version1, TradingPnlAttribution.OpeningGreeks, TradingPnlReport.SelectedBump, null, time, bump)
        { PricingPolicy = heldPolicy };
        _ = TradingPnlReport.Admit(legacy, openFrame, closeFrame);
        var legacyJson = JsonSerializer.Serialize(legacy, RiskJobs.Json);
        if (legacyJson.Contains("volatilityDynamics", StringComparison.Ordinal))
            throw new Exception($"Legacy TradingPnlRequest must omit null volatilityDynamics: {legacyJson}");

        // Surface-bound with explicit sticky_strike_v1 / sticky_moneyness_model_v1 + OpeningGreeksWithVolatility admitted cleanly.
        foreach (var dynamics in new[] { VolSurfaceDynamics.StickyStrike, VolSurfaceDynamics.StickyMoneynessModel })
        {
            var req = legacy with
            {
                AttributionPolicy = TradingPnlAttribution.OpeningGreeksWithVolatility,
                PricingPolicy = surfacePolicy,
                VolatilityDynamics = dynamics
            };
            _ = TradingPnlReport.Admit(req, openFrame, closeFrame);
        }

        // Invalid dynamics refused vol_dynamics.
        Reject("vol_dynamics", () => TradingPnlReport.Admit(legacy with
        {
            AttributionPolicy = TradingPnlAttribution.OpeningGreeksWithVolatility,
            PricingPolicy = surfacePolicy,
            VolatilityDynamics = "sticky_delta_v1"
        }, openFrame, closeFrame));

        // Dynamics paired with option_implied_volatility_held_v1 refused vol_dynamics_policy.
        Reject("vol_dynamics_policy", () => TradingPnlReport.Admit(legacy with
        {
            AttributionPolicy = TradingPnlAttribution.OpeningGreeksWithVolatility,
            PricingPolicy = heldPolicy,
            VolatilityDynamics = VolSurfaceDynamics.StickyMoneynessModel
        }, openFrame, closeFrame));

        // Dynamics paired with legacy OpeningGreeks attribution refused pnl_context.
        Reject("pnl_context", () => TradingPnlReport.Admit(legacy with
        {
            AttributionPolicy = TradingPnlAttribution.OpeningGreeks,
            PricingPolicy = surfacePolicy,
            VolatilityDynamics = VolSurfaceDynamics.StickyMoneynessModel
        }, openFrame, closeFrame));

        // OpeningGreeksWithVolatility without explicit VolatilityDynamics refused pnl_context.
        Reject("pnl_context", () => TradingPnlReport.Admit(legacy with
        {
            AttributionPolicy = TradingPnlAttribution.OpeningGreeksWithVolatility,
            PricingPolicy = surfacePolicy,
            VolatilityDynamics = null
        }, openFrame, closeFrame));

        // Policies expose attributions and volatilityDynamicsChoices.
        var policiesJson = JsonSerializer.SerializeToNode(TradingPnlReport.Policies, RiskJobs.Json)!.AsObject();
        var attrs = policiesJson["attributions"]!.AsArray().Select(n => n!.GetValue<string>()).ToArray();
        var choices = policiesJson["volatilityDynamicsChoices"]!.AsArray().Select(n => n!["id"]!.GetValue<string>()).ToArray();
        if (!attrs.Contains(TradingPnlAttribution.OpeningGreeks) || !attrs.Contains(TradingPnlAttribution.OpeningGreeksWithVolatility) ||
            !choices.SequenceEqual([VolSurfaceDynamics.StickyStrike, VolSurfaceDynamics.StickyMoneynessModel]))
            throw new Exception($"Unexpected TradingPnlReport.Policies shape: {policiesJson}");

        // PnlEndpointReceipt omits VolSurfaceBindings when null and round-trips when populated.
        var emptyReceipt = new PnlEndpointReceipt(JsonSerializer.SerializeToElement(new { id = openFrame.Id }),
            new ReadInputCoordinates(new(2026, 10, 15), OpenAt, "default", 1), [bookId], [], [], [], null);
        var emptyReceiptJson = JsonSerializer.Serialize(emptyReceipt, RiskJobs.Json);
        if (emptyReceiptJson.Contains("volSurfaceBindings", StringComparison.Ordinal))
            throw new Exception($"Null VolSurfaceBindings must be omitted from PnlEndpointReceipt: {emptyReceiptJson}");

        var pin = new RetainedVolSurfaceBinding(Guid.NewGuid(), new VolSurfaceProductRef(RefCatalog, RefRevision, "nymex_on"),
            Guid.NewGuid(), 1, Guid.NewGuid(), 1, Guid.NewGuid(), VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein);
        var pinnedReceipt = emptyReceipt with { VolSurfaceBindings = [pin] };
        var pinnedRt = JsonSerializer.Deserialize<PnlEndpointReceipt>(JsonSerializer.Serialize(pinnedReceipt, RiskJobs.Json), RiskJobs.Json)!;
        if (pinnedRt.VolSurfaceBindings?.Length != 1 || pinnedRt.VolSurfaceBindings.Value[0] != pin)
            throw new Exception("PnlEndpointReceipt VolSurfaceBindings round-trip mismatch.");

        Console.WriteLine("PASS TradingPnlReport admission, policies, and bound-surface receipt serialization verified");
    }

    private static void JointCurveOnlyAndMixedPartitionAdmission()
    {
        static JsonElement SetField(JsonElement row, string name, string value)
        {
            var obj = JsonNode.Parse(row.GetRawText())!.AsObject();
            obj[name] = value;
            return JsonSerializer.SerializeToElement(obj);
        }

        // Two distinct market partitions under sticky_moneyness_model_v1:
        // Partition A: transport_wing_rule = 'refuse', fitted log-moneyness [-0.15, 0.15] around base futures price ~100.
        // Partition B: transport_wing_rule = 'model_continuation_v1', distinct volatility input.
        var a = PreviewDataChecks.Fixture(1);
        var b = PreviewDataChecks.Fixture(1);
        a.References["units"] = [JsonSerializer.SerializeToElement(new { code = "mwh", symbol = "MWh" })];
        foreach (var f in new[] { a, b })
            f.Definitions["curves"] = [.. f.Definitions["curves"].Select(r => SetField(r, "name", "Synthetic " + r.Text("code")))];
        var manifestB = a.Manifest with { RevisionId = b.Manifest.RevisionId };
        b.Definitions["revisions"] = [JsonSerializer.SerializeToElement(new
        {
            catalog_id = manifestB.CatalogId, id = manifestB.RevisionId,
            reference_catalog_id = manifestB.ReferenceCatalogId, reference_revision_id = manifestB.ReferenceRevisionId, state = "sealed"
        })];
        var dataA = new PreviewData(a.Manifest, a.Definitions, a.References, a.Observations);
        var dataB = new PreviewData(manifestB, b.Definitions, a.References, b.Observations);
        var ctxId = Guid.NewGuid();
        var snapA = dataA.Snapshot(a.Frame).WithKnowledge(ctxId, a.Frame.At);
        var snapB = dataB.Snapshot(b.Frame).WithKnowledge(ctxId, b.Frame.At);
        var resolved = new ResolvedCalculationContext(ctxId, "synthetic-sticky-joint", snapA.ValuationAt, snapA.Knowledge!.KnownAt, snapA.ValuationAt, snapA.MarketCutoff);

        var reqA = new CurveRequest(new(dataA.DefinitionRevision, "future"), dataA.Contracts[0].Key);
        var reqB = new CurveRequest(new(dataB.DefinitionRevision, "future"), dataB.Contracts[0].Key);
        var expA = dataA.Model.Compile(snapA, [reqA], false, resolved);
        var expB = dataB.Model.Compile(snapB, [reqB], false, resolved);
        var ptA = expA.Points[(reqA, InputUse.Variable)];
        var ptB = expB.Points[(reqB, InputUse.Variable)];
        var planA = ConnectedCurves.Compile(expA.Definitions, [ptA], resolved, new Visible());
        var planB = ConnectedCurves.Compile(expB.Definitions, [ptB], resolved, new Visible());
        var basePriceA = ConnectedScenario.Base(planA).Price(ptA).ToUnitPriceExact().Value;
        var basePriceB = ConnectedScenario.Base(planB).Price(ptB).ToUnitPriceExact().Value;

        var smile = new SmileParameters(LatticeDecimal.Parse("0.4"), LatticeDecimal.Parse("-0.2"), LatticeDecimal.Parse("0.3"));
        var volAId = Guid.NewGuid();
        var volBId = Guid.NewGuid();
        var surfAId = Guid.NewGuid();
        var surfBId = Guid.NewGuid();
        var volA = new VolatilityInput(volAId, "0.4", VolatilityInput.Annualized)
        {
            SurfaceId = surfAId,
            Transport = new SurfaceSliceTransport(reqA, LatticeDecimal.Parse(basePriceA.ToString()), basePriceA,
                VolModels.QuadraticLogMoneyness, "fitted", smile, LatticeDecimal.Parse("-0.15"), LatticeDecimal.Parse("0.15"),
                VolTransportWingRules.Refuse),
        };
        var volB = new VolatilityInput(volBId, "0.4", VolatilityInput.Annualized)
        {
            SurfaceId = surfBId,
            Transport = new SurfaceSliceTransport(reqB, LatticeDecimal.Parse(basePriceB.ToString()), basePriceB,
                VolModels.QuadraticLogMoneyness, "fitted", smile, LatticeDecimal.Parse("-0.15"), LatticeDecimal.Parse("0.15"),
                VolTransportWingRules.ModelContinuation),
        };

        var bookId = Guid.NewGuid();
        ValuationPortfolio Hold(Instrument inst) => ValuationPortfolio.FromTrades(
            [new(Guid.NewGuid(), bookId, [new(Guid.NewGuid(), inst, new(ExactDecimal.Parse("1"), inst.UnitQuantity.Specification))])],
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null));

        var connectedA = RiskEngine.PrepareConnected(
            ConnectedValuation.Prepare(ConnectedScenario.Base(planA, volatilityDynamics: VolSurfaceDynamics.StickyMoneynessModel), snapA),
            ImmutableDictionary<CurveRequest, CurvePointKey>.Empty.Add(reqA, ptA),
            [Hold(new StickyProbeInstrument(reqA, planA.Points[ptA].Unit, volA))]);
        var connectedB = RiskEngine.PrepareConnected(
            ConnectedValuation.Prepare(ConnectedScenario.Base(planB, volatilityDynamics: VolSurfaceDynamics.StickyMoneynessModel), snapB),
            ImmutableDictionary<CurveRequest, CurvePointKey>.Empty.Add(reqB, ptB),
            [Hold(new StickyProbeInstrument(reqB, planB.Points[ptB].Unit, volB))]);

        var policy = PortfolioRiskPreview.AccountingPricingPolicy with { FuturesOptions = FuturesOptionValuationPolicy.SurfaceBound };
        var partA = new PortfolioValuation.MarketPartition(dataA, a.Frame, snapA, connectedA, [PortfolioValuation.SwapMeasure],
            new(dataA.DefinitionRevision.RevisionId, planA.ManifestId, FuturesMarketBinding.Implementation, [], []), new(1, 1));
        var partB = new PortfolioValuation.MarketPartition(dataB, b.Frame, snapB, connectedB, [PortfolioValuation.SwapMeasure],
            new(dataB.DefinitionRevision.RevisionId, planB.ManifestId, FuturesMarketBinding.Implementation, [], []), new(1, 1));
        var prepared = new PortfolioValuation.Prepared(a.Frame.Id, new("2040-01-10", null, a.Frame.At.ToString("O"), ctxId),
            policy, [partA, partB], [], [], []);

        var axisA = CurveRiskAxes.Resolve(prepared, new("market_quote", new("contract", reqA.Curve, Contract: reqA.Contract)), default);
        PortfolioJointRiskRequest ScenarioReq(ImmutableArray<CurveShiftRequest> shifts, ImmutableArray<PortfolioVolatilityShiftRequest> vols = default) =>
            new(PortfolioJointRiskRequest.Version1,
                new("sticky_joint_admission", "1", ConnectedRiskScenarioSet.Independent,
                    [new("s1", "Sample 1", shifts, vols)]), null);

        // 1. Curve-only in-range shift (+5 on F0=100 -> k' ≈ -0.0488 inside [-0.15, 0.15]) succeeds.
        _ = PortfolioJointRisk.Resolve(prepared, ScenarioReq([new(axisA.Request, "5", CurveShift.ParentAdditive)]), default);

        // 2. Curve-only out-of-range shift (+30 on F0=100 -> k' ≈ -0.2624 outside [-0.15, 0.15]) refused vol_dynamics_wing_refused.
        Reject("vol_dynamics_wing_refused", () =>
            PortfolioJointRisk.Resolve(prepared, ScenarioReq([new(axisA.Request, "30", CurveShift.ParentAdditive)]), default));

        // 3. Stressed parent (+10) + curve-only sample (+10) combined (+20 -> k' ≈ -0.1823 outside [-0.15, 0.15]) refused vol_dynamics_wing_refused.
        Reject("vol_dynamics_wing_refused", () =>
            PortfolioJointRisk.Resolve(prepared, ScenarioReq([new(axisA.Request, "10", CurveShift.ParentAdditive)]), default,
                stress: [new PortfolioCurveShift(axisA, ExactDecimal.Parse("10"))]));

        // 4. Mixed two-partition sample: Partition A gets curve-only shift crossing refuse wing (+30), Partition B gets explicit vol shift only.
        Reject("vol_dynamics_wing_refused", () =>
            PortfolioJointRisk.Resolve(prepared, ScenarioReq(
                [new(axisA.Request, "30", CurveShift.ParentAdditive)],
                [new(volBId, "0.05", VolatilityShift.ParentAdditive)]), default));

        // 5. Combined curve + additive volatility shift in Partition A pushing transported volatility negative refused scenario_volatility.
        Reject("scenario_volatility", () =>
            PortfolioJointRisk.Resolve(prepared, ScenarioReq(
                [new(axisA.Request, "5", CurveShift.ParentAdditive)],
                [new(volAId, "-0.50", VolatilityShift.ParentAdditive)]), default));

        Console.WriteLine("PASS PortfolioJointRisk.Resolve validates curve-only, stressed-parent, and multi-partition sticky-moneyness samples before queueing");
    }

    private sealed class Visible : ICurveBindingResolver
    {
        public CurveKey Resolve(LogicalCurveKey curve, ResolvedCalculationContext context) => throw new NotSupportedException();
        public void RequireVisible(CurveKey curve, ResolvedCalculationContext context) { }
    }

    private sealed record StickyProbeInstrument : ApiSidedProbe
    {
        public override bool SupportsQuantityScaling => true;
        private readonly CurveRequest dependency;
        private readonly VolatilityInput volatility;
        public override ReferenceKey Currency { get; }
        public override Quantity UnitQuantity { get; }
        public StickyProbeInstrument(CurveRequest dependency, PriceUnit unit, VolatilityInput volatility)
            : base(Guid.NewGuid(), unit.Currency, unit.Quantity, [dependency],
                context => context.ExactPrice(dependency).ExactTimes(new(ExactDecimal.Parse("1"), unit.Quantity)), "synthetic_sticky_probe_v1")
        {
            this.dependency = dependency;
            this.volatility = volatility;
            Currency = unit.Currency;
            UnitQuantity = new(ExactDecimal.Parse("1"), unit.Quantity);
        }
        public override UnitPricingContract Declare(UnitValuationContext context) =>
            new(Id, "synthetic_sticky_probe_v1", [dependency], UnitQuantity.Specification, Currency)
            {
                Time = ValuationTimeDependency.Independent,
                Volatility = [volatility],
            };
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        throw new Exception($"Expected MarketDataException '{code}'.");
    }
}
