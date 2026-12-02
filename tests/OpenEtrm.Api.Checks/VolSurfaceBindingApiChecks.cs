using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Trading;

// Increment 2 (D507 / D509) API-layer contract checks without a database:
// - FuturesOptionValuationPolicy.SurfaceBound admission and Physical/CashFunding refusal,
// - FuturesOptionMarket.CalibrationTreePrices returns 0 for surface-backed receipts,
// - RiskPricingPolicies offers explicit opt-in surface-bound-v1 while keeping base as default,
// - VolSurfaceBindingStore command normalization and deterministic refusal messages.
internal static class VolSurfaceBindingApiChecks
{
    private static readonly Guid RefCatalog = Guid.Parse("00000000-0000-0000-0000-00000000d511");
    private static readonly Guid RefRevision = Guid.Parse("00000000-0000-0000-0000-00000000d512");
    private static readonly Guid DefId = Guid.Parse("00000000-0000-0000-0000-00000000d513");

    internal static void Run()
    {
        // 1. FuturesOptionValuationPolicy.SurfaceBound validation & lifecycle refusal.
        var surfacePolicy = FuturesOptionValuationPolicy.SurfaceBound;
        if (surfacePolicy.ScenarioPolicy != FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            throw new Exception($"Expected SurfaceBound ScenarioPolicy '{FuturesOptionPricing.SurfaceBoundScenarioPolicy}', got '{surfacePolicy.ScenarioPolicy}'.");
        _ = surfacePolicy.Validate();
        _ = (surfacePolicy with { NumericalPolicy = OptionNumericalPolicies.LeisenReimer }).Validate();
        Reject("option_policy", () => (surfacePolicy with { Physical = new(FuturesOptionPhysicalValuationPolicy.Version, []) }).Validate());
        Reject("option_policy", () => (surfacePolicy with { CashFunding = new(FuturesOptionCashValuationPolicy.Version, []) }).Validate());
        Reject("option_policy", () => (surfacePolicy with { ScenarioPolicy = "unknown_scenario_policy_v1" }).Validate());
        Reject("option_policy", () => CloseBookRiskJobs.Validate(new(Guid.NewGuid(), [Guid.NewGuid()], "valuation_instant_v1",
            "require_actuals_v1", "ppa_coverage_v1", "exact_bundle_whole_operation_v1", PpaCapabilities.Version, RiskPricingPolicies.SurfaceBound)));
        Console.WriteLine("PASS FuturesOptionValuationPolicy.SurfaceBound validates opt-in policy and refuses physical/cash/close-automation projections");

        // 2. CalibrationTreePrices returns 0 for surface-backed anchors/fallbacks while keeping held-IV counts unchanged.
        var seriesKey = new ReferenceKey(new(RefCatalog, RefRevision), "ON_TEST");
        var anchorRef = new VolSurfaceAnchorRef(Guid.NewGuid(), DefId, 1, Guid.NewGuid());
        var surfSolved = new FuturesOptionCalibrationReceipt(Guid.NewGuid(), seriesKey, OptionNumericalPolicies.CoxRossRubinstein,
            FuturesOptionPricing.SurfaceBoundScenarioPolicy, "3", "0.25", "1", FuturesOptionPricing.SolvedMode, "0.45", null, null, null, null)
            { Surface = anchorRef };
        var surfFallback = new FuturesOptionCalibrationReceipt(Guid.NewGuid(), seriesKey, OptionNumericalPolicies.CoxRossRubinstein,
            FuturesOptionPricing.SurfaceBoundScenarioPolicy, "3", "1", "1", ImpliedVolatility.FallbackMode, null, "0", null, null, "1")
            { Surface = anchorRef };
        var heldSolved = new FuturesOptionCalibrationReceipt(Guid.NewGuid(), seriesKey, OptionNumericalPolicies.CoxRossRubinstein,
            FuturesOptionPricing.ScenarioPolicy, "3", "0.25", "1", FuturesOptionPricing.SolvedMode, "0.45", "0", 10, "3", null);
        var heldFallback = new FuturesOptionCalibrationReceipt(Guid.NewGuid(), seriesKey, OptionNumericalPolicies.CoxRossRubinstein,
            FuturesOptionPricing.ScenarioPolicy, "3", "1", "1", ImpliedVolatility.FallbackMode, null, "0", null, null, "1");
        if (FuturesOptionMarket.CalibrationTreePrices([surfSolved, surfFallback]) != 0)
            throw new Exception("Surface-backed receipts must count 0 calibration tree prices.");
        if (FuturesOptionMarket.CalibrationTreePrices([heldSolved, heldFallback]) != 13)
            throw new Exception("Held-IV calibration tree price counts must remain unchanged (12 + 1 = 13).");
        Console.WriteLine("PASS CalibrationTreePrices counts zero calibration solves for surface-backed receipts");

        // 3. RiskPricingPolicies: opt-in surface-bound-v1 offered without changing base default or whole-books count.
        var basePolicy = RiskPricingPolicies.Base;
        var surfacePricing = RiskPricingPolicies.SurfaceBound;
        if (basePolicy.FuturesOptions?.ScenarioPolicy != FuturesOptionPricing.ScenarioPolicy ||
            surfacePricing.FuturesOptions?.ScenarioPolicy != FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            throw new Exception("RiskPricingPolicies.Base must remain option_implied_volatility_held_v1 and SurfaceBound must opt into vol_surface_bound_v1.");
        var allChoices = RiskPricingPolicies.Choices(true, true);
        if (!allChoices.Select(c => c.Id).SequenceEqual(["base", "surface-bound-v1", "native-gas-v1"]) ||
            allChoices.Count(c => c.WholeBooksOnly) != 1 ||
            !RiskPricingPolicies.Choices(false, false).Select(c => c.Id).SequenceEqual(["base", "surface-bound-v1"]))
            throw new Exception($"Unexpected RiskPricingPolicies choices: {string.Join(',', allChoices.Select(c => c.Id))}");
        if (!RiskPricingPolicies.Same(RiskPricingPolicies.Resolve(null, false, null), basePolicy) ||
            !RiskPricingPolicies.Same(RiskPricingPolicies.Resolve(surfacePricing, false, [Guid.NewGuid()]), surfacePricing))
            throw new Exception("RiskPricingPolicies.Resolve must default to Base and accept explicit SurfaceBound for books or trades.");
        JsonObject Report(PortfolioValuationPolicy p) => new() { ["inputs"] = new JsonObject { ["pricingPolicy"] = JsonSerializer.SerializeToNode(p, RiskJobs.Json) } };
        if (RiskPricingPolicies.StatedId(Report(surfacePricing)) != "surface-bound-v1")
            throw new Exception("RiskPricingPolicies.StatedId did not recognize surface-bound-v1.");
        Console.WriteLine("PASS RiskPricingPolicies offers opt-in surface-bound-v1 while keeping base default");

        // 4. VolSurfaceBindingStore command normalization & deterministic refusals.
        var at = DateTimeOffset.Parse("2026-10-16T21:00:00Z");
        var product = new VolSurfaceProductRef(RefCatalog, RefRevision, " nymex_on ");
        var cmd = new VolSurfaceBindingCommand(Guid.NewGuid(), product, 0, new(DefId, 1), at, "  Desk binding approval  ");
        var normalized = VolSurfaceBindingStore.NormalizeCommand(cmd);
        if (normalized.Product.Code != "nymex_on" || normalized.Reason != "Desk binding approval")
            throw new Exception($"Unexpected normalized binding command: {normalized}");
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { RequestId = Guid.Empty }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { ExpectedRevision = -1 }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Reason = "   " }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Reason = new string('x', 501) }));
        Reject("vol_surface_binding_product", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Product = product with { ReferenceCatalogId = Guid.Empty } }));
        Reject("vol_surface_binding_product", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Product = product with { Code = " " } }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Definition = new(Guid.Empty, 1) }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Definition = new(DefId, 0) }));
        Reject("vol_surface_binding_input", () => VolSurfaceBindingStore.NormalizeCommand(cmd with { Definition = new(DefId, 65) }));
        Console.WriteLine("PASS VolSurfaceBindingStore command normalization validates product, target definition, revision and reason");

        foreach (var code in new[]
        {
            "vol_surface_binding_missing", "vol_surface_binding_denied", "vol_surface_binding_source",
            "vol_surface_binding_context", "vol_surface_binding_product", "vol_surface_binding_stale",
            "vol_surface_binding_request_conflict", "vol_surface_binding_time",
            "vol_surface_missing", "vol_surface_solver_policy", "vol_surface_stale"
        })
        {
            if (string.IsNullOrWhiteSpace(VolSurfaceBindingStore.Refusal(code)))
                throw new Exception($"Missing refusal message for '{code}'.");
        }
        Console.WriteLine("PASS Increment 2 binding and valuation refusal codes map cleanly");
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        catch (MarketDataException error) { throw new Exception($"Expected '{code}', got '{error.Code}': {error.Message}"); }
        throw new Exception($"Expected MarketDataException '{code}'.");
    }
}
