using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;

// Increment 4 (D516) API-layer contract checks without a database:
// - relative default volatility shock normalization and publish/record refusal bounds,
// - D408 OptionSurfaceAnalytics volatilityBumpBasis pinning, mismatch refusal, and pre-0468 compatibility,
// - separate vega and relativeVega scaling/subtotalling in OptionPositionAnalytics and OptionStrategyRead,
// - PortfolioRiskRequest wire contract (backward-compatible omission when unset, strict vol bump/stress shapes),
// - PortfolioJointRisk multiplicative volatility shifts and statistical-method exclusions.
internal static class VolSurfaceShockApiChecks
{
    private static readonly PnlBumpSelection Bump = new(1, 2, "0.000001", "0.15", "0.1");
    private static readonly ClockRule Utc = new("UTC", "fixed_offset", 0, null, null);
    private static readonly Guid Catalog = Guid.Parse("00000000-0000-0000-0000-00000000d516");
    private static readonly Guid RefCatalog = Guid.Parse("00000000-0000-0000-0000-00000000d517");
    private static readonly Guid RefRevision = Guid.Parse("00000000-0000-0000-0000-00000000d518");
    private static readonly Guid DefId = Guid.Parse("00000000-0000-0000-0000-00000000d519");
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-10-16T21:00:00Z", CultureInfo.InvariantCulture);

    internal static void Run()
    {
        RelativeDefaults();
        SensitivityBasisPinning();
        PositionAndStrategyRelativeVega();
        PortfolioRiskWireAndJointContracts();
        Console.WriteLine("Vol surface shock API checks passed.");
    }

    private static void RelativeDefaults()
    {
        var pub = new VolSurfaceDefinitionPublishRequest(Guid.NewGuid(), DefId, 1, 1,
            new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.050"));
        var normalizedPub = VolSurfaceDefinitionStore.NormalizePublish(pub);
        if (normalizedPub.ShockDefault!.Basis != VolSurfaceShockDefault.Relative || normalizedPub.ShockDefault.Amount != "0.05")
            throw new Exception($"Unexpected normalized relative publish shock: {normalizedPub.ShockDefault}.");
        Reject("vol_surface_shock_default", () => VolSurfaceDefinitionStore.NormalizePublish(pub with { ShockDefault = new("relative", "0.5") }));
        Reject("vol_surface_shock_default", () => VolSurfaceDefinitionStore.NormalizePublish(pub with { ShockDefault = new("relative", "0") }));
        Reject("vol_surface_shock_default", () => VolSurfaceDefinitionStore.NormalizePublish(pub with { ShockDefault = new("trading_ticks", "0.05") }));

        var owner = new VolSurfaceShockOwner(Catalog, DefId, 1);
        var cmd = new VolSurfaceShockDefaultCommand(Guid.NewGuid(), owner, 1,
            new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.100"), At, "  Desk relative step  ");
        var normalizedCmd = VolSurfaceShockDefaultStore.NormalizeCommand(cmd);
        if (normalizedCmd.Default.Basis != VolSurfaceShockDefault.Relative || normalizedCmd.Default.Amount != "0.1")
            throw new Exception($"Unexpected normalized relative command shock: {normalizedCmd.Default}.");
        Reject("vol_surface_shock_default", () => VolSurfaceShockDefaultStore.NormalizeCommand(cmd with { Default = new("relative", "0.5") }));
        Console.WriteLine("PASS relative shock default publish and record commands normalize (0, 0.5) and refuse boundaries");
    }

    private static void SensitivityBasisPinning()
    {
        var offeredRel = JsonSerializer.SerializeToNode(OptionSurfaceAnalytics.OfferedFor("0.050", VolSurfaceShockDefault.Relative), RiskJobs.Json)!.AsObject();
        if (offeredRel["volatilityBump"]!.GetValue<string>() != "0.05" || offeredRel["volatilityBumpBasis"]!.GetValue<string>() != "relative")
            throw new Exception($"OfferedFor relative unexpected: {offeredRel}.");

        var relReq = new OptionSensitivityRequest(FuturesOptionSensitivities.Policy, Bump, "0.050", Utc, VolSurfaceShockDefault.Relative);
        var pinnedRel = OptionSurfaceAnalytics.Pin(relReq, null, "0.05", VolSurfaceShockDefault.Relative);
        if (pinnedRel["volatilityBump"]!.GetValue<string>() != "0.05" || pinnedRel["volatilityBumpBasis"]!.GetValue<string>() != "relative")
            throw new Exception($"Pinned relative sensitivity unexpected: {pinnedRel}.");
        var plannedRel = OptionSurfaceAnalytics.Plan(pinnedRel, At);
        if (plannedRel.Selection.VolatilityBump != ExactDecimal.Parse("0.05") ||
            plannedRel.Selection.VolatilityBumpBasis != VolSurfaceShockDefault.Relative ||
            plannedRel.Stated.VolatilityBumpBasis != VolSurfaceShockDefault.Relative)
            throw new Exception($"Planned relative sensitivity unexpected: {plannedRel.Selection} / {plannedRel.Stated}.");

        // Basis mismatch or omitted basis against relative active default must be refused explicitly.
        var omittedBasis = new OptionSensitivityRequest(FuturesOptionSensitivities.Policy, Bump, "0.05", Utc);
        Reject("vol_surface_shock_default_mismatch", () => OptionSurfaceAnalytics.Pin(omittedBasis, null, "0.05", VolSurfaceShockDefault.Relative));
        Reject("vol_surface_shock_default_mismatch", () => OptionSurfaceAnalytics.Pin(relReq with { VolatilityBumpBasis = VolSurfaceShockDefault.Absolute }, null, "0.05", VolSurfaceShockDefault.Relative));
        Reject("vol_surface_shock_default_mismatch", () => OptionSurfaceAnalytics.Pin(relReq, null, "0.05", VolSurfaceShockDefault.Absolute));
        Reject("option_sensitivity_policy", () => OptionSurfaceAnalytics.Pin(relReq with { VolatilityBump = "0.5" }, null, "0.5", VolSurfaceShockDefault.Relative));
        Reject("option_sensitivity_policy", () => OptionSurfaceAnalytics.Pin(relReq with { VolatilityBumpBasis = "trading_ticks" }, null));

        // Legacy caller omitting volatilityBumpBasis against absolute default stays compatible.
        var legacyAbs = new OptionSensitivityRequest(FuturesOptionSensitivities.Policy, Bump, "0.01", Utc);
        var pinnedAbs = OptionSurfaceAnalytics.Pin(legacyAbs, null, "0.01", VolSurfaceShockDefault.Absolute);
        var plannedAbs = OptionSurfaceAnalytics.Plan(pinnedAbs, At);
        if (plannedAbs.Selection.VolatilityBumpBasis != VolSurfaceShockDefault.Absolute || plannedAbs.Stated.VolatilityBumpBasis != VolSurfaceShockDefault.Absolute)
            throw new Exception($"Legacy absolute sensitivity planning unexpected: {plannedAbs.Stated}.");
        Console.WriteLine("PASS OptionSurfaceAnalytics pins and verifies volatilityBumpBasis while keeping legacy absolute compatible");
    }

    private static void PositionAndStrategyRelativeVega()
    {
        const string model = "smile_quadratic_log_moneyness_v1";
        var expiry = DateTimeOffset.Parse("2027-01-26T19:30:00Z", CultureInfo.InvariantCulture);
        ExactDecimal D(string s) => ExactDecimal.Parse(s);
        OptionMeasure M(string? v, string? missing = null) => new(v is null ? null : D(v), missing);
        JsonElement Row(object row) => JsonSerializer.SerializeToElement(row);

        var defRev = Guid.Parse("00000000-0000-0000-0000-00000000d011");
        var pos = new FuturesOptionPosition(
            Row(new
            {
                trade_id = Guid.Parse("00000000-0000-0000-0000-000000001001"),
                option_instrument_id = Guid.Parse("00000000-0000-0000-0000-000000001002"),
                premium_instrument_id = Guid.Parse("00000000-0000-0000-0000-000000001003"),
                definition_revision_id = defRev,
                revision = 1,
                reference_catalog_id = RefCatalog,
                reference_revision_id = RefRevision,
                series_code = "on_f27_c3",
                lots = "2",
                closed_lots = "0",
                expired = false,
                trade_reference = 101
            }),
            Row(new { id = Guid.Parse("00000000-0000-0000-0000-00000000b011"), name = "Desk A" }),
            Row(new
            {
                product_code = "synthetic_on",
                product_name = "Synthetic gas options",
                underlying_product_name = "Synthetic gas future",
                delivery_from = "2027-01-01",
                delivery_to = "2027-02-01",
                option_right = "call",
                strike = "3",
                expiry_at = expiry.ToString("O", CultureInfo.InvariantCulture),
                underlying_series_code = "synthetic_ng_f27",
                multiplier = "10000",
                unit = "contract",
                quote_unit = "MMBtu",
                currency = "USD",
                currency_code = "usd",
                quote_quantity_code = "synthetic_MMBtu",
                quote_multiplier = "1"
            }));

        var analytics = new OptionSeriesSensitivities(Guid.NewGuid(), D("0.2"), D("0.01"), M("0.5"), M("1.5"), M("0.004"), M("-0.002"))
        {
            RelativeVega = M("0.0016")
        };
        var stated = new SurfaceSensitivities(FuturesOptionSensitivities.Policy, 1, 2, "0.000001", "0.15", "0.1", D("0.05"), "request", "UTC", At.AddDays(1))
        {
            VolatilityBumpBasis = VolSurfaceShockDefault.Relative
        };
        var surface = new VolSurfaceResult(model, [D("3")],
            [new(expiry, "synthetic_ng_f27", LatticeDecimal.Parse("3.0"), "fitted", null, 0, null, null, [], D("3"))],
            [new(new("on_f27_c3", OptionRight.Call, D("3"), expiry, "synthetic_ng_f27", D("0.2"), "solved", null), null, null, null, false, null) { Analytics = analytics }])
        {
            Sensitivities = stated
        };

        var built = OptionPositionAnalytics.Build(model, [pos], _ => new(surface, null));
        var group = built["groups"]![0]!.AsObject();
        var row = group["rows"]![0]!.AsObject();
        if (group["sensitivities"]!["volatilityBumpBasis"]!.GetValue<string>() != "relative")
            throw new Exception($"Expected group sensitivities volatilityBumpBasis 'relative', got {group["sensitivities"]}.");
        // vega = 0.004 * 10000 * 2 = 80; relativeVega = 0.0016 * 10000 * 2 = 32 (kept strictly separate!)
        if (row["vega"]!["amount"]!.GetValue<string>() != "80" || row["relativeVega"]!["amount"]!.GetValue<string>() != "32" ||
            group["subtotal"]!["vega"]!["amount"]!.GetValue<string>() != "80" ||
            group["subtotal"]!["relativeVega"]!["amount"]!.GetValue<string>() != "32")
            throw new Exception($"Expected separate vega=80 and relativeVega=32, got row={row}, subtotal={group["subtotal"]}.");
        var totalKeys = built["totals"]![0]!.AsObject().Select(p => p.Key).Order().ToArray();
        if (!totalKeys.SequenceEqual(["currency", "currencyReference", "theta", "value"]))
            throw new Exception($"Cross-underlying totals must never combine vega or relativeVega: {string.Join(',', totalKeys)}.");

        // Pre-0468 surface with RelativeVega == null stays analysed and marks relativeVega missing.
        var preSurface = surface with
        {
            Sensitivities = stated with { VolatilityBumpBasis = null },
            Series = [surface.Series[0] with { Analytics = analytics with { RelativeVega = null } }]
        };
        var preBuilt = OptionPositionAnalytics.Build(model, [pos], _ => new(preSurface, null));
        var preRow = preBuilt["groups"]![0]!["rows"]![0]!.AsObject();
        if (preRow["state"]!.GetValue<string>() != "analysed" || preRow["relativeVega"]!["amount"] is not null ||
            preRow["relativeVega"]!["missing"]!.GetValue<string>() != "not_recorded")
            throw new Exception($"Pre-0468 surface without relativeVega unexpected: {preRow}.");

        // Strategy offer echoes volatilityBumpBasis and Compose totals relativeVega separately.
        var offer = OptionStrategyRead.Offer(surface, expiry, At, expiry, Utc, Utc, OptionStrategyRead.SurfaceClock);
        if (offer["offered"]!["sensitivities"]!["volatilityBumpBasis"]!.GetValue<string>() != "relative" ||
            offer["offered"]!["sensitivities"]!["volatilityBump"]!.GetValue<string>() != "0.05")
            throw new Exception($"Strategy offer did not echo relative bump basis: {offer["offered"]!["sensitivities"]}.");

        var reference = new ReferenceRevision(RefCatalog, RefRevision);
        ReferenceKey R(string code) => new(reference, code);
        var call = new FuturesOptionInstrument(new(R("on_f27_c3"), R("synthetic_on"), R("synthetic_ng_f27"),
            new(OptionRight.Call, D("3"), expiry, "american", "exercise_into_future"), D("10000"), R("USD"),
            R("contract"), D("0.001"), "synthetic_auto_exercise_v1", false, null, FuturesOptionInstrument.PremiumPaidUpFront));
        ImmutableArray<OptionStrategyLeg> legs = [new(call, D("2"), D("0.07"))];
        var composed = OptionStrategyRead.Compose(legs, OptionStrategies.AtExpiry(legs, [D("2.5"), D("3.5")]),
            ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty, ImmutableDictionary<Guid, string>.Empty,
            new Dictionary<Guid, OptionSeriesSensitivities> { [call.Id] = analytics with { InstrumentId = call.Id } },
            At.AddDays(1), [], null);
        if (composed["strategy"]!["vega"]!["amount"]!.GetValue<string>() != "80" ||
            composed["strategy"]!["relativeVega"]!["amount"]!.GetValue<string>() != "32")
            throw new Exception($"Strategy compose must separate vega and relativeVega: {composed["strategy"]}.");
        Console.WriteLine("PASS OptionPositionAnalytics and OptionStrategyRead keep vega and relativeVega strictly separate");
    }

    private static void PortfolioRiskWireAndJointContracts()
    {
        var defRev = Guid.NewGuid();
        var ctx = new FuturesReadRequest(Guid.NewGuid(), TradingBlotter.Convention, "retained", Guid.NewGuid());
        var policy = new PortfolioValuationPolicy(CurveModel.NumericalPolicy, RiskEngine.ExactNumericalPolicy,
            FuturesRisk.Implementation, SwapStore.Convention, "rate_zero_curve_v1", "log_linear_discount_v1",
            QuoteBump.Convention, "trading_tick", 1, "estimate_until_actual_v1", FuturesOptionValuationPolicy.SurfaceBound);
        var plain = new PortfolioRiskRequest(ctx, [Guid.NewGuid()], [], [], PortfolioRiskPreview.Convention,
            RiskEngine.ExactNumericalPolicy, policy, "holdings", []);
        var plainJson = JsonSerializer.Serialize(plain, RiskJobs.Json);
        if (plainJson.Contains("volatilityBumps", StringComparison.Ordinal) || plainJson.Contains("volatilityStress", StringComparison.Ordinal))
            throw new Exception($"Curve-only PortfolioRiskRequest must omit null volatility fields for backward compatibility: {plainJson}");

        var target = new VolSurfaceShockTargetRequest(defRev, new VolSurfaceProductRef(RefCatalog, RefRevision, "nymex_on"));
        var withVol = plain with
        {
            VolatilityBumps =
            [
                new(target, VolSurfaceShockDefault.Absolute, "0.01", ConnectedVolatilityBump.AbsoluteConvention),
                new(target, VolSurfaceShockDefault.Relative, "0.05", ConnectedVolatilityBump.RelativeConvention)
            ],
            VolatilityStress =
            [
                new(target, "0.10", VolatilityShift.ParentMultiplicative)
            ]
        };
        var volJson = JsonSerializer.Serialize(withVol, RiskJobs.Json);
        var roundTrip = JsonSerializer.Deserialize<PortfolioRiskRequest>(volJson, RiskJobs.Json)!;
        if (roundTrip.VolatilityBumps?.Length != 2 || roundTrip.VolatilityStress?.Length != 1 ||
            roundTrip.VolatilityBumps.Value[1].Basis != VolSurfaceShockDefault.Relative ||
            roundTrip.VolatilityStress.Value[0].Convention != VolatilityShift.ParentMultiplicative)
            throw new Exception($"PortfolioRiskRequest volatility wire round-trip failed: {volJson}");

        // Disallow unknown fields on volatility shock requests.
        var badBumpJson = """{"target":{"definitionRevisionId":"00000000-0000-0000-0000-000000000001","product":{"referenceCatalogId":"00000000-0000-0000-0000-000000000002","referenceRevisionId":"00000000-0000-0000-0000-000000000003","code":"nymex_on"}},"basis":"absolute","size":"0.01","convention":"absolute_annualized_volatility_symmetric_v1","extra":1}""";
        try
        {
            _ = JsonSerializer.Deserialize<VolSurfaceBumpRequest>(badBumpJson, RiskJobs.Json);
            throw new Exception("Unknown member on VolSurfaceBumpRequest must be refused.");
        }
        catch (JsonException) { }

        // Joint risk admits multiplicative volatility shifts > -1 and refuses <= -1 or 0.
        var rev = new DefinitionRevision(Guid.NewGuid(), Guid.NewGuid());
        var factor = new CurveRiskAxisRequest("market_quote", new("parallel", new(rev, "synthetic_curve")));
        PortfolioJointRiskRequest JointVol(string size, string conv) =>
            new(PortfolioJointRiskRequest.Version1,
                new("vol_joint", "1", ConnectedRiskScenarioSet.Independent,
                    [new("s1", "Relative vol stress", [], [new(Guid.NewGuid(), size, conv)])]), null);
        PortfolioJointRisk.Validate(JointVol("0.10", VolatilityShift.ParentMultiplicative));
        PortfolioJointRisk.Validate(JointVol("-0.50", VolatilityShift.ParentMultiplicative));
        Reject("risk_joint_contract", () => PortfolioJointRisk.Validate(JointVol("-1", VolatilityShift.ParentMultiplicative)));
        Reject("risk_joint_contract", () => PortfolioJointRisk.Validate(JointVol("-1.25", VolatilityShift.ParentMultiplicative)));
        Reject("risk_joint_contract", () => PortfolioJointRisk.Validate(JointVol("0", VolatilityShift.ParentMultiplicative)));
        Reject("risk_joint_contract", () => PortfolioJointRisk.Validate(JointVol("0.10", "unsupported_vol_convention")));

        // Policy refusal helper exists for vol_surface_shock_policy.
        if (!VolSurfaceBindingStore.RefusalCode("vol_surface_shock_policy") ||
            string.IsNullOrWhiteSpace(VolSurfaceBindingStore.Refusal("vol_surface_shock_policy")))
            throw new Exception("vol_surface_shock_policy must have an explicit deterministic refusal message.");

        // M7: OptionStrategyRead.Validate refuses omitted volatilityBumpBasis rather than silently defaulting to absolute.
        var expiry = DateTimeOffset.Parse("2027-01-26T19:30:00Z", CultureInfo.InvariantCulture);
        var stratNoBasis = new OptionStrategyAnalyzeRequest(
            new FuturesReadRequest(Guid.NewGuid(), FuturesOptionInstrument.PremiumPaidUpFront, "current"),
            "synthetic_on", expiry, [new("on_f27_c3", "buy", 1, ExactDecimal.Parse("0.08"))],
            new(ExactDecimal.Parse("2.5"), ExactDecimal.Parse("3.5"), 11), [At], default,
            FuturesOptionValuationPolicy.Release2,
            new OptionSensitivityRequest(FuturesOptionSensitivities.Policy, Bump, "0.05", Utc, null),
            OptionStrategies.ExerciseRule);
        Reject("option_sensitivity_policy", () => OptionStrategyRead.Validate(stratNoBasis));
        OptionStrategyRead.Validate(stratNoBasis with { Sensitivities = stratNoBasis.Sensitivities with { VolatilityBumpBasis = VolSurfaceShockDefault.Relative } });
        Console.WriteLine("PASS portfolio risk wire contract, multiplicative joint vol shifts, strategy explicit basis, and vol_surface_shock_policy refusal verified");
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        throw new Exception($"Expected MarketDataException '{code}'.");
    }
}
