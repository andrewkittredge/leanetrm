using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

// Increment 1 (D512) API-layer contract checks without a database:
// - surface definition save/publish normalization and refusal mapping,
// - dated volatility shock default normalization and refusal mapping,
// - D408 OptionSurfaceAnalytics accepting any valid absolute default shock and refusing bump/default mismatch,
// - VolSurfaceStore request contracts and deterministic worker refusal codes.
internal static class VolSurfaceDefinitionApiChecks
{
    private static readonly PnlBumpSelection Bump = new(1, 2, "0.000001", "0.15", "0.1");
    private static readonly ClockRule Utc = new("UTC", "fixed_offset", 0, null, null);
    private static readonly Guid Catalog = Guid.Parse("00000000-0000-0000-0000-00000000d501");
    private static readonly Guid RefCatalog = Guid.Parse("00000000-0000-0000-0000-00000000d502");
    private static readonly Guid RefRevision = Guid.Parse("00000000-0000-0000-0000-00000000d503");
    private static readonly Guid DefId = Guid.Parse("00000000-0000-0000-0000-00000000d504");

    internal static void Run()
    {
        var at = DateTimeOffset.Parse("2026-10-16T21:00:00Z");

        // 1. D408 analytics accept any valid absolute surface shock default and pin canonical text.
        var bump02 = new OptionSensitivityRequest(FuturesOptionSensitivities.Policy, Bump, "0.020", Utc);
        var pinned = OptionSurfaceAnalytics.Pin(bump02, null, "0.02");
        if (pinned["volatilityBump"]!.GetValue<string>() != "0.02")
            throw new Exception($"Expected canonical volatilityBump '0.02', got {pinned["volatilityBump"]}.");
        var planned = OptionSurfaceAnalytics.Plan(pinned, at);
        if (planned.Selection.VolatilityBump != ExactDecimal.Parse("0.02") || planned.Stated.VolatilityBump != ExactDecimal.Parse("0.02"))
            throw new Exception($"Planned volatility bump mismatch: {planned.Selection.VolatilityBump} / {planned.Stated.VolatilityBump}.");

        var offered02 = JsonSerializer.SerializeToNode(OptionSurfaceAnalytics.OfferedFor("0.02"), RiskJobs.Json)!.AsObject();
        if (offered02["volatilityBump"]!.GetValue<string>() != "0.02" || offered02["policy"]!.GetValue<string>() != FuturesOptionSensitivities.Policy)
            throw new Exception($"OfferedFor(0.02) unexpected: {offered02}.");

        Reject("vol_surface_shock_default_mismatch", () => OptionSurfaceAnalytics.Pin(bump02, null, "0.01"));
        Reject("option_sensitivity_policy", () => OptionSurfaceAnalytics.Pin(bump02 with { VolatilityBump = "0" }, null, "0.02"));
        Reject("option_sensitivity_policy", () => OptionSurfaceAnalytics.Pin(bump02 with { VolatilityBump = "1" }, null, "0.02"));
        Reject("option_sensitivity_policy", () => OptionSurfaceAnalytics.Pin(bump02 with { VolatilityBump = "0.000000000000000001" }, null, "0.02"));
        Console.WriteLine("PASS D408 sensitivity pinning accepts valid non-0.01 default shocks and refuses mismatch or invalid bumps");

        // 2. Surface definition save/publish request normalization.
        var product = new VolSurfaceProductRef(RefCatalog, RefRevision, "nymex_on");
        var draft = new VolSurfaceDefinitionTerms("nymex_on_default", "NYMEX ON Default", product, VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein);
        var save = new VolSurfaceDefinitionSaveRequest(Guid.NewGuid(), draft);
        var normalizedSave = VolSurfaceDefinitionStore.NormalizeSave(save);
        if (normalizedSave.Definition.Code != "nymex_on_default" || normalizedSave.Definition.Product.Code != "nymex_on")
            throw new Exception("Normalized save request changed valid fields.");
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizeSave(save with { RequestId = Guid.Empty }));
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizeSave(save with { Definition = null! }));
        Reject("vol_surface_product", () => VolSurfaceDefinitionStore.NormalizeSave(save with { Definition = draft with { Product = product with { ReferenceCatalogId = Guid.Empty } } }));
        Reject("vol_model_unknown", () => VolSurfaceDefinitionStore.NormalizeSave(save with { Definition = draft with { Model = "smile_unknown_v1" } }));

        var publish = new VolSurfaceDefinitionPublishRequest(Guid.NewGuid(), DefId, 1, 1, new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.0150"));
        var normalizedPublish = VolSurfaceDefinitionStore.NormalizePublish(publish);
        if (normalizedPublish.ShockDefault!.Amount != "0.015")
            throw new Exception($"Expected canonical publish shock default '0.015', got '{normalizedPublish.ShockDefault.Amount}'.");
        Reject("vol_surface_shock_default_required", () => VolSurfaceDefinitionStore.NormalizePublish(publish with { ShockDefault = null }));
        if (VolSurfaceDefinitionStore.NormalizePublish(publish with { ShockDefault = new("relative", "0.050") }).ShockDefault!.Amount != "0.05")
            throw new Exception("Relative shock default 0.05 must be accepted and canonicalized.");
        Reject("vol_surface_shock_default", () => VolSurfaceDefinitionStore.NormalizePublish(publish with { ShockDefault = new("relative", "0.5") }));
        Reject("vol_surface_shock_default", () => VolSurfaceDefinitionStore.NormalizePublish(publish with { ShockDefault = new("trading_ticks", "0.05") }));
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizePublish(publish with { RequestId = Guid.Empty }));
        Reject("vol_surface_definition", () => VolSurfaceDefinitionStore.NormalizePublish(publish with { Version = 0 }));
        Console.WriteLine("PASS surface definition save and atomic publish requests validate explicit terms and canonicalize required default shock");

        // 3. Dated shock default command normalization.
        var owner = new VolSurfaceShockOwner(Catalog, DefId, 1);
        var cmd = new VolSurfaceShockDefaultCommand(Guid.NewGuid(), owner, 1, new VolSurfaceShockDefault(VolSurfaceShockDefault.Absolute, "0.0250"), at, "  Desk calibration step  ");
        var normalizedCmd = VolSurfaceShockDefaultStore.NormalizeCommand(cmd);
        if (normalizedCmd.Default.Amount != "0.025" || normalizedCmd.Reason != "Desk calibration step")
            throw new Exception($"Normalized shock default command unexpected: {normalizedCmd}.");
        Reject("vol_surface_shock_default_input", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { RequestId = Guid.Empty }));
        Reject("vol_surface_shock_default_input", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { ExpectedRevision = -1 }));
        Reject("vol_surface_shock_default_input", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { Reason = "   " }));
        Reject("vol_surface_shock_owner", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { Owner = owner with { Version = 0 } }));
        Reject("vol_surface_shock_default", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { Default = new("absolute", "1") }));
        Console.WriteLine("PASS dated volatility shock default commands validate owner, revision, absolute shock and reason");

        // 4. Deterministic refusal codes and messages.
        foreach (var code in new[]
        {
            "vol_surface_definition_required", "vol_surface_definition_source", "vol_surface_definition_mismatch",
            "vol_surface_shock_default_stale", "vol_surface_shock_default_mismatch", "vol_surface_shock_default_context"
        })
        {
            if (!VolSurfaceStore.Refusal(code))
                throw new Exception($"VolSurfaceStore.Refusal must classify '{code}' as deterministic.");
            if (string.IsNullOrWhiteSpace(VolSurfaceDefinitionStore.Refusal(code)))
                throw new Exception($"Missing refusal message for '{code}'.");
        }
        if (string.IsNullOrWhiteSpace(VolSurfaceDefinitionStore.Refusal("vol_surface_definition_ambiguous")))
            throw new Exception("Missing refusal message for 'vol_surface_definition_ambiguous'.");
        foreach (var code in new[]
        {
            "vol_surface_shock_default_denied", "vol_surface_shock_default_source", "vol_surface_shock_default_context",
            "vol_surface_shock_owner", "vol_surface_shock_default_stale", "vol_surface_shock_default_request_conflict",
            "vol_surface_shock_default_time", "vol_surface_shock_default_required", "vol_surface_shock_default_publication",
            "vol_surface_shock_default_mismatch"
        })
        {
            if (string.IsNullOrWhiteSpace(VolSurfaceShockDefaultStore.Refusal(code)))
                throw new Exception($"Missing shock-default refusal message for '{code}'.");
        }
        Console.WriteLine("PASS surface definition and shock default refusal codes map to explicit deterministic messages");
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        throw new Exception($"Expected MarketDataException '{code}'.");
    }
}
