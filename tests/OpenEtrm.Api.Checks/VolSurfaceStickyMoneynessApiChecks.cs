using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

// Increment 3 (D520) API-layer contract checks without a database:
// - VolSurfaceDefinitionStore.NormalizeSave accepts null, model_continuation_v1, and refuse transportWingRule and rejects invalid values,
// - VolSurfaceBindingStore.RefusalCode / Refusal cover all vol_dynamics_* codes,
// - PortfolioRiskRequest wire round-trip omits null volatilityDynamics for pre-0473 compatibility and preserves explicit values,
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

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        throw new Exception($"Expected MarketDataException '{code}'.");
    }
}
