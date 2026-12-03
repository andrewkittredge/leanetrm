using System.Collections.Immutable;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

// Increment 3 (D512 / D520): sticky_moneyness_model_v1 smooth smile transport,
// transport wing rules (model_continuation_v1 vs refuse), gap expiry refusal
// (vol_dynamics_unfitted), combined relative shocks, PriceSteps refresh under
// curve stress, Scenario.Id continuity, dynamics-named Greeks, and P&L explain
// fixed-strike vs fixed-moneyness option volatility attribution.
internal static class VolSurfaceStickyMoneynessChecks
{
    private static readonly OptionNumericalPolicy Crr = OptionNumericalPolicies.Require(OptionNumericalPolicies.CoxRossRubinstein);
    private static readonly OptionNumericalPolicy Black76 = OptionNumericalPolicies.Require(OptionNumericalPolicies.Black76);
    private static readonly IVolModel Model = VolModels.Require(VolModels.QuadraticLogMoneyness);
    private static readonly DateTimeOffset At = new(2026, 6, 1, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CloseAt = new(2026, 6, 2, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expiry = new(2026, 9, 1, 18, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset GapExpiry = new(2026, 10, 1, 18, 30, 0, TimeSpan.Zero);
    private static readonly DefinitionRevision Definitions = new(Guid.Parse("10000000-0000-0000-0000-000000000001"), Guid.Parse("20000000-0000-0000-0000-000000000001"));
    private static readonly ReferenceRevision References = new(Guid.Parse("10000000-0000-0000-0000-000000000001"), Guid.Parse("30000000-0000-0000-0000-000000000001"));
    private static readonly ReferenceKey Usd = new(References, "usd");
    private static readonly ReferenceKey Mmbtu = new(References, "mmbtu");
    private static readonly ReferenceKey Lot = new(References, "option_lot");
    private static readonly ReferenceKey Product = new(References, "on");
    private static readonly ReferenceKey UnderlyingSeries = new(References, "ng_v26");
    private static readonly ReferenceKey GapUnderlyingSeries = new(References, "ng_x26");
    private static readonly ReferenceKey Quote = new(References, "usd_mmbtu");
    private static readonly PriceUnit PriceUnit = new(Usd, Mmbtu, D("1"));

    internal static void Run()
    {
        Check("definition draft validates optional transport wing rule without silent defaults", WingRuleAndDynamicsValidation);
        Check("base PV under sticky_moneyness_model_v1 matches sticky_strike_v1 bit-for-bit on fitted slices and preserves Scenario.Id continuity", BaseParityAndScenarioIdentity);
        Check("smooth smile transport matches direct European Black-76 and American CRR repricing and converges smoothly across half/nominal/double gamma", SmoothTransportAndGammaConvergence);
        Check("combined sticky moneyness plus parallel relative and layered volatility shocks follow (sigma_base + delta_hat) * (1 + h) in exact SignedRatio", CombinedRelativeAndLayeredShocks);
        Check("transport wing rule model_continuation_v1 continues smoothly and refuses non-positive continuation while refuse rejects out-of-range moves", WingRulesBehavior);
        Check("gap expiry refuses sticky_moneyness_model_v1 with vol_dynamics_unfitted even at base PV without falling back to sticky strike", GapExpiryAndMissingWingRuleRefusals);
        Check("RiskEngine.WithLayer re-resolves DeclaredPriceSteps under curve stress when sticky_moneyness_model_v1 is active", PriceStepsRefreshUnderCurveStress);
        Check("P&L explain fixed-moneyness vega attributes pure smile-slide move cleanly without double-counting skew P&L", PnlExplainFixedMoneynessVsFixedStrike);
        Console.WriteLine("Vol surface sticky moneyness checks passed.");
    }

    private static void WingRuleAndDynamicsValidation()
    {
        var noWing = VolSurfaceDefinitions.Validate(
            new VolSurfaceDefinitionDraft("on_v1", "ON Default", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein),
            FuturesOptionTerms.American);
        if (noWing.TransportWingRule is not null)
            throw new Exception("Omitted transport wing rule must stay null, never silently defaulted.");

        var cont = VolSurfaceDefinitions.Validate(
            new VolSurfaceDefinitionDraft("on_v2", "ON Model Continuation", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein, VolTransportWingRules.ModelContinuation),
            FuturesOptionTerms.American);
        Equal(VolTransportWingRules.ModelContinuation, cont.TransportWingRule!, "model continuation");

        var refuse = VolSurfaceDefinitions.Validate(
            new VolSurfaceDefinitionDraft("on_v3", "ON Refuse Wings", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.Black76, VolTransportWingRules.Refuse),
            FuturesOptionTerms.European);
        Equal(VolTransportWingRules.Refuse, refuse.TransportWingRule!, "refuse wings");

        Refused("vol_surface_definition", () => VolSurfaceDefinitions.Validate(
            new VolSurfaceDefinitionDraft("on_bad", "Bad Wing", "ON", VolModels.QuadraticLogMoneyness, OptionNumericalPolicies.CoxRossRubinstein, "flat_wing_v1"),
            FuturesOptionTerms.American));

        if (VolSurfaceDynamics.ValidateOptional(null) is not null)
            throw new Exception("Null volatility dynamics must stay null.");
        Equal(VolSurfaceDynamics.StickyStrike, VolSurfaceDynamics.ValidateOptional(VolSurfaceDynamics.StickyStrike)!, "sticky strike");
        Equal(VolSurfaceDynamics.StickyMoneynessModel, VolSurfaceDynamics.ValidateOptional(VolSurfaceDynamics.StickyMoneynessModel)!, "sticky moneyness");
        Refused("vol_dynamics", () => VolSurfaceDynamics.ValidateOptional("sticky_delta_approx_v1"));

        Equal("sticky_strike_delta", VolSurfaceDynamics.DeltaMeasure(VolSurfaceDynamics.StickyStrike), "ss delta measure");
        Equal("sticky_strike_gamma", VolSurfaceDynamics.GammaMeasure(VolSurfaceDynamics.StickyStrike), "ss gamma measure");
        Equal("sticky_moneyness_delta", VolSurfaceDynamics.DeltaMeasure(VolSurfaceDynamics.StickyMoneynessModel), "sm delta measure");
        Equal("sticky_moneyness_gamma", VolSurfaceDynamics.GammaMeasure(VolSurfaceDynamics.StickyMoneynessModel), "sm gamma measure");
        Equal("sticky_moneyness_mixed_gamma", VolSurfaceDynamics.MixedGammaMeasure(VolSurfaceDynamics.StickyMoneynessModel), "sm mixed gamma measure");
        Equal("fixed_moneyness_vega", VolSurfaceDynamics.VegaMeasure(VolSurfaceDynamics.StickyMoneynessModel), "sm vega measure");
        Equal("fixed_strike_vega", VolSurfaceDynamics.VegaMeasure(VolSurfaceDynamics.StickyStrike), "ss vega measure");
    }

    private static void BaseParityAndScenarioIdentity()
    {
        var chain = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation);
        var baseNull = ConnectedScenario.Base(chain.Basis.Connected.Scenario.Plan);
        var baseStickyStrike = ConnectedScenario.Base(chain.Basis.Connected.Scenario.Plan, volatilityDynamics: VolSurfaceDynamics.StickyStrike);
        var baseStickyMoneyness = ConnectedScenario.Base(chain.Basis.Connected.Scenario.Plan, volatilityDynamics: VolSurfaceDynamics.StickyMoneynessModel);

        // Scenario.Id continuity: null and sticky_strike_v1 must produce the exact pre-0473 hash; sticky_moneyness_model_v1 must differ.
        Equal(baseNull.Id, baseStickyStrike.Id, "null and sticky_strike_v1 preserve exact base scenario ID");
        if (baseNull.Id == baseStickyMoneyness.Id)
            throw new Exception("sticky_moneyness_model_v1 must produce a distinct base scenario ID.");

        // Transport metadata must be [JsonIgnore] on VolatilityInput so UnitPricingContract JSON stays clean.
        var prepSS = chain.Prepare(VolSurfaceDynamics.StickyStrike);
        var prepSM = chain.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var contractJson = JsonSerializer.Serialize(prepSM.UnitContracts);
        if (contractJson.Contains("Transport", StringComparison.OrdinalIgnoreCase) || contractJson.Contains("Parameters", StringComparison.OrdinalIgnoreCase))
            throw new Exception($"UnitPricingContract JSON leaked internal transport metadata: {contractJson}");

        var runSS = RiskEngine.CalculateExact(prepSS, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var runSM = RiskEngine.CalculateExact(prepSM, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        Equal(runSS.Groups[0].BaseValues.Single().Value.ToExactString(), runSM.Groups[0].BaseValues.Single().Value.ToExactString(), "exact base PV parity");
        for (var i = 0; i < runSS.Groups[0].BasePositions.Length; i++)
            Equal(runSS.Groups[0].BasePositions[i].Value.ToExactString(), runSM.Groups[0].BasePositions[i].Value.ToExactString(), $"position {i} base PV parity");

        Equal(VolSurfaceDynamics.StickyMoneynessModel, runSM.Groups[0].VolatilityDynamics!, "run echoes volatility dynamics");
        Equal(VolSurfaceDynamics.StickyStrike, runSS.Groups[0].VolatilityDynamics!, "sticky strike echoes volatility dynamics");
    }

    private static void SmoothTransportAndGammaConvergence()
    {
        // 1. European Black-76: verify exact repricing at F + h and F - h and smooth half/nominal/double gamma convergence.
        var eu = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation);
        var euSS = eu.Prepare(VolSurfaceDynamics.StickyStrike);
        var euSM = eu.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var bumpSize = D("0.1");
        var bump = eu.FuturesBump(bumpSize);

        var runSS = RiskEngine.CalculateExact(euSS, [bump], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var runSM = RiskEngine.CalculateExact(euSM, [bump], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        // Verify receipts echo VolatilityDynamics.
        Equal(VolSurfaceDynamics.StickyMoneynessModel, runSM.Groups[0].Factors[0].UpScenario.VolatilityDynamics!, "up receipt dynamics");

        var expiry = eu.Surface.Result.Expiries.Single(e => e.ExpiryAt == Expiry);
        var smileParams = expiry.Parameters!;
        var f0 = eu.BaseFutures;
        var fUp = f0 + L("0.1");
        var fDown = f0 - L("0.1");

        // Compare every position's up/down value and delta/gamma directly against independent Black-76 formula evaluation!
        foreach (var opt in eu.HeldOptions)
        {
            var binding = eu.Bindings[opt.Id];
            var sigmaBase = binding.Calibration.AnchorVolatility!.Value;
            var strike = LatticeDecimal.From(opt.Series.Terms.Strike);
            var k0 = (strike / f0).Ln();
            var kUp = (strike / fUp).Ln();
            var kDown = (strike / fDown).Ln();
            var sigmaUp = sigmaBase + Model.Evaluate(smileParams, kUp) - Model.Evaluate(smileParams, k0);
            var sigmaDown = sigmaBase + Model.Evaluate(smileParams, kDown) - Model.Evaluate(smileParams, k0);

            var expectedUp = ExactMoney.FromMoney(new Money(
                EuropeanFuturesOptionModel.UnitPrice(opt.Series.Terms, fUp, sigmaUp, binding.DiscountToExpiry, At, Black76).ToExact(), Usd))
                .Scale(opt.Series.Multiplier);
            var expectedDown = ExactMoney.FromMoney(new Money(
                EuropeanFuturesOptionModel.UnitPrice(opt.Series.Terms, fDown, sigmaDown, binding.DiscountToExpiry, At, Black76).ToExact(), Usd))
                .Scale(opt.Series.Multiplier);

            var actual = runSM.Groups[0].Factors[0].Positions.Single(p => p.ValuationId == opt.Id);
            Equal(expectedUp.ToExactString(), actual.Values.Up.ToExactString(), $"EU {opt.Series.Key.Code} sticky-moneyness up PV");
            Equal(expectedDown.ToExactString(), actual.Values.Down.ToExactString(), $"EU {opt.Series.Key.Code} sticky-moneyness down PV");

            // Under negative skew (b < 0), when F rises k' = ln(K/F') falls so sigma_hat(k') rises -> higher call & put value ->
            // sticky-moneyness delta > sticky-strike delta for positive-vega long options!
            var actualSS = runSS.Groups[0].Factors[0].Positions.Single(p => p.ValuationId == opt.Id);
            if (actual.Values.Delta.Value.CompareTo(actualSS.Values.Delta.Value) <= 0)
                throw new Exception($"Expected negative skew to increase sticky-moneyness delta above sticky-strike delta for {opt.Series.Key.Code}: SM={actual.Values.Delta.Value.ToExactString()}, SS={actualSS.Values.Delta.Value.ToExactString()}");
        }

        // Half / nominal / double finite differences for European sticky moneyness must converge tightly (smooth C^inf transport, no C^0 corner).
        var fdReq = new ConnectedFiniteDifferenceRequest(ConnectedFiniteDifferenceRequest.HalfNominalDouble,
            [new ConnectedSensitivityAxis("f0", new PriceSensitivityInput(eu.FuturesBump(D("0.04"))),
                new FiniteDifferenceTolerance(D("0.0001"), D("0.01")),
                new FiniteDifferenceTolerance(D("0.0001"), D("0.02")))],
            []);
        var fdRun = RiskEngine.CalculateFiniteDifferences(euSM, fdReq, RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var gammaResult = fdRun.Derivatives.Single(d => d.Formula == RiskEngine.CentralGamma);
        if (!gammaResult.Groups[0].Totals.Single().Estimate.Stable)
            throw new Exception("Expected smooth sticky-moneyness gamma to converge across half/nominal/double steps.");

        // 2. American CRR: verify exact repricing at F + h against direct CRR tree with transported volatility.
        var am = SyntheticChain.Create(FuturesOptionTerms.American, Crr, VolTransportWingRules.ModelContinuation);
        var amSM = am.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var amRun = RiskEngine.CalculateExact(amSM, [am.FuturesBump(D("0.2"))], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var amExpiry = am.Surface.Result.Expiries.Single(e => e.ExpiryAt == Expiry);
        var amOpt = am.HeldOptions[0];
        var amBinding = am.Bindings[amOpt.Id];
        var amStrike = LatticeDecimal.From(amOpt.Series.Terms.Strike);
        var amFUp = am.BaseFutures + L("0.2");
        var amSigmaUp = amBinding.Calibration.AnchorVolatility!.Value
            + Model.Evaluate(amExpiry.Parameters!, (amStrike / amFUp).Ln())
            - Model.Evaluate(amExpiry.Parameters!, (amStrike / am.BaseFutures).Ln());
        var expectedAmUp = ExactMoney.FromMoney(new Money(
            AmericanFuturesOptionModel.UnitPrice(amOpt.Series.Terms, amFUp, amSigmaUp, amBinding.DiscountToExpiry, At, Crr, CancellationToken.None).ToExact(), Usd))
            .Scale(amOpt.Series.Multiplier);
        Equal(expectedAmUp.ToExactString(), amRun.Groups[0].Factors[0].Positions.Single(p => p.ValuationId == amOpt.Id).Values.Up.ToExactString(), "American CRR sticky-moneyness up PV");
    }

    private static void CombinedRelativeAndLayeredShocks()
    {
        var eu = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation);
        var prepared = eu.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var surfaceId = eu.Surface.Source.SurfaceRevisionId;
        var futureTarget = new ContractCurveTarget(eu.FuturesRequest.Curve, eu.FuturesRequest.Contract);

        // Apply +0.15 futures shift AND +0.10 parallel relative vol shift -> sigma' = (sigma_base + hat(k') - hat(k)) * 1.10
        var combined = RiskEngine.WithLayer(prepared,
            [new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("0.15"), CurveShift.ParentAdditive)],
            null,
            [new VolatilityShift(surfaceId, D("0.1"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]);

        // Add an outer +0.02 absolute shift -> sigma'' = (sigma_base + hat(k') - hat(k)) * 1.10 + 0.02
        var layered = RiskEngine.WithLayer(combined, [], null,
            [new VolatilityShift(surfaceId, D("0.02"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]);

        var runCombined = RiskEngine.CalculateExact(combined, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var runLayered = RiskEngine.CalculateExact(layered, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        var expiry = eu.Surface.Result.Expiries.Single(e => e.ExpiryAt == Expiry);
        var opt = eu.HeldOptions[0];
        var binding = eu.Bindings[opt.Id];
        var fNew = eu.BaseFutures + L("0.15");
        var strike = LatticeDecimal.From(opt.Series.Terms.Strike);
        var deltaHat = Model.Evaluate(expiry.Parameters!, (strike / fNew).Ln()) - Model.Evaluate(expiry.Parameters!, (strike / eu.BaseFutures).Ln());
        SignedRatio.TryParse(binding.Calibration.AnchorVolatility!.Value.ToString(), out var baseRatio);
        SignedRatio.TryParse(deltaHat.ToString(), out var deltaRatio);
        var exactCombinedRatio = (baseRatio + deltaRatio) * new SignedRatio(11, 10);
        var exactLayeredRatio = exactCombinedRatio + new SignedRatio(2, 100);
        var sigmaCombined = LatticeDecimal.Parse(exactCombinedRatio.Format(30, MidpointRounding.ToEven));
        var sigmaLayered = LatticeDecimal.Parse(exactLayeredRatio.Format(30, MidpointRounding.ToEven));

        var expectedCombined = ExactMoney.FromMoney(new Money(
            EuropeanFuturesOptionModel.UnitPrice(opt.Series.Terms, fNew, sigmaCombined, binding.DiscountToExpiry, At, Black76).ToExact(), Usd))
            .Scale(opt.Series.Multiplier);
        var expectedLayered = ExactMoney.FromMoney(new Money(
            EuropeanFuturesOptionModel.UnitPrice(opt.Series.Terms, fNew, sigmaLayered, binding.DiscountToExpiry, At, Black76).ToExact(), Usd))
            .Scale(opt.Series.Multiplier);

        Equal(expectedCombined.ToExactString(), runCombined.Groups[0].BasePositions.Single(p => p.ValuationId == opt.Id).Value.ToExactString(), "combined sticky moneyness * (1+h)");
        Equal(expectedLayered.ToExactString(), runLayered.Groups[0].BasePositions.Single(p => p.ValuationId == opt.Id).Value.ToExactString(), "layered sticky moneyness * (1+h) + add");
    }

    private static void WingRulesBehavior()
    {
        // Outermost fitted strike is K = 2.50 (lowest fitted strike).
        // Under wingRule == "refuse":
        //   - Base PV succeeds (k' == k = k_min is within [k_min, k_max]).
        //   - Moving F UP (+0.05) decreases k' = ln(2.50 / F') < k_min -> refuses vol_dynamics_wing_refused!
        //   - Moving F DOWN (-0.05) moves k' INWARD (> k_min, <= k_max) for K = 2.50, while K = 4.00 (highest fitted strike) moves k' > k_max -> refuses vol_dynamics_wing_refused!
        var refuseLowestOnly = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.Refuse, heldIndices: [0]);
        var prepRefuse = refuseLowestOnly.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var baseRun = RiskEngine.CalculateExact(prepRefuse, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        if (baseRun.Groups[0].BaseValues.Single().Value.CompareTo(ExactMoney.Parse("0", Usd)) <= 0)
            throw new Exception("Expected positive base PV on outermost fitted strike.");

        var futureTarget = new ContractCurveTarget(refuseLowestOnly.FuturesRequest.Curve, refuseLowestOnly.FuturesRequest.Contract);
        // Downward move pulls K=2.50 inward (k' > k_min) -> succeeds!
        var inward = RiskEngine.WithShifts(prepRefuse, [new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("-0.05"), CurveShift.ParentAdditive)]);
        _ = RiskEngine.CalculateExact(inward, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        // Upward move pushes K=2.50 beyond k_min -> refused!
        Refused("vol_dynamics_wing_refused", () => RiskEngine.WithShifts(prepRefuse,
            [new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("0.05"), CurveShift.ParentAdditive)]));

        // Symmetric bump around outermost strike also refuses because up leg leaves [k_min, k_max].
        Refused("vol_dynamics_wing_refused", () => RiskEngine.CalculateExact(prepRefuse, [refuseLowestOnly.FuturesBump(D("0.05"))],
            RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings));

        // Under model_continuation_v1:
        //   - Same upward move beyond k_min succeeds smoothly when continuation stays positive.
        var contLowestOnly = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation, heldIndices: [0]);
        var prepCont = contLowestOnly.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var contUp = RiskEngine.WithShifts(prepCont, [new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("0.05"), CurveShift.ParentAdditive)]);
        _ = RiskEngine.CalculateExact(contUp, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        //   - Large move on a concave smile (c < 0) where sigma_hat(k') <= 0 refuses vol_dynamics_nonpositive!
        var concave = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation,
            smileA: "0.40", smileB: "0", smileC: "-2.0", heldIndices: [0]);
        var concaveParams = concave.Surface.Result.Expiries.Single().Parameters!;
        if (concaveParams.C.CompareTo(L("0")) >= 0)
            throw new Exception($"Expected concave fitted smile (C < 0), got C = {concaveParams.C}.");
        var prepConcave = concave.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        // Move futures up so k' = ln(2.50 / 12.00) ≈ -1.568 -> a + b*k' + c*k'^2 < 0 -> vol_dynamics_nonpositive!
        Refused("vol_dynamics_nonpositive", () => RiskEngine.WithShifts(prepConcave,
            [new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("8.8"), CurveShift.ParentAdditive)]));
    }

    private static void GapExpiryAndMissingWingRuleRefusals()
    {
        // 1. Missing transport wing rule (null) refuses vol_dynamics_wing_rule_missing even at base PV.
        var noWing = SyntheticChain.Create(FuturesOptionTerms.European, Black76, transportWingRule: null);
        Refused("vol_dynamics_wing_rule_missing", () => noWing.Prepare(VolSurfaceDynamics.StickyMoneynessModel));

        // 2. Gap expiry (only 3 strikes -> vol_fit_insufficient_strikes) refuses vol_dynamics_unfitted even at base PV!
        var gap = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation, includeGapExpiry: true);
        // Sticky strike still prices the gap expiry's solved anchors cleanly.
        var ssGap = gap.Prepare(VolSurfaceDynamics.StickyStrike, includeGapHolding: true);
        _ = RiskEngine.CalculateExact(ssGap, [], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        // Sticky moneyness refuses vol_dynamics_unfitted (never falls back to sticky strike).
        Refused("vol_dynamics_unfitted", () => gap.Prepare(VolSurfaceDynamics.StickyMoneynessModel, includeGapHolding: true));

        // 3. Held IV (option_implied_volatility_held_v1, no bound surface) refuses vol_dynamics_policy under sticky_moneyness_model_v1.
        Refused("vol_dynamics_policy", () => noWing.PrepareHeldIv(VolSurfaceDynamics.StickyMoneynessModel));

        // 4. F6: Non-positive BaseFutures or Strike refuses scenario_volatility in VolSurfaceTransport.RequireStickyMoneyness.
        var validParams = new SmileParameters(L("0.40"), L("-0.1"), L("0.1"));
        Refused("scenario_volatility", () => VolSurfaceTransport.RequireStickyMoneyness(
            new SurfaceSliceTransport(noWing.FuturesRequest, L("0"), D("3.2"), VolModels.QuadraticLogMoneyness, "fitted", validParams, L("-0.2"), L("0.2"), VolTransportWingRules.ModelContinuation)));
        Refused("scenario_volatility", () => VolSurfaceTransport.RequireStickyMoneyness(
            new SurfaceSliceTransport(noWing.FuturesRequest, L("3.2"), D("0"), VolModels.QuadraticLogMoneyness, "fitted", validParams, L("-0.2"), L("0.2"), VolTransportWingRules.ModelContinuation)));
    }

    private static void PriceStepsRefreshUnderCurveStress()
    {
        var am = SyntheticChain.Create(FuturesOptionTerms.American, Crr, VolTransportWingRules.ModelContinuation, heldIndices: [3]); // ATM call
        var prepSS = am.Prepare(VolSurfaceDynamics.StickyStrike);
        var prepSM = am.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var futureInput = prepSM.Factors.Single().Input;
        var baseStep = prepSM.DeclaredPriceSteps[futureInput];
        Equal(prepSS.DeclaredPriceSteps[futureInput].ToString(), baseStep.ToString(), "base price steps match");

        // Under negative skew, shifting futures UP by +0.30 moves k' lower -> transported sigma' increases -> CRR price step increases!
        var futureTarget = new ContractCurveTarget(am.FuturesRequest.Curve, am.FuturesRequest.Contract);
        var shift = new CurveShift(CurveShockCoordinate.MarketQuote, futureTarget, PriceUnit, D("0.3"), CurveShift.ParentAdditive);
        var stressedSS = RiskEngine.WithShifts(prepSS, [shift]);
        var stressedSM = RiskEngine.WithShifts(prepSM, [shift]);

        Equal(baseStep.ToString(), stressedSS.DeclaredPriceSteps[futureInput].ToString(), "sticky strike keeps base-vol step on curve shift");
        if (stressedSM.DeclaredPriceSteps[futureInput].CompareTo(baseStep) <= 0)
            throw new Exception($"Expected sticky-moneyness curve stress to refresh DeclaredPriceStep above {baseStep}; got {stressedSM.DeclaredPriceSteps[futureInput]}.");

        var opt = am.HeldOptions[0];
        var binding = am.Bindings[opt.Id];
        var expiry = am.Surface.Result.Expiries.Single(e => e.ExpiryAt == Expiry);
        var strike = LatticeDecimal.From(opt.Series.Terms.Strike);
        var sigmaStressed = binding.Calibration.AnchorVolatility!.Value
            + Model.Evaluate(expiry.Parameters!, (strike / (am.BaseFutures + L("0.3"))).Ln())
            - Model.Evaluate(expiry.Parameters!, (strike / am.BaseFutures).Ln());
        var expectedStep = AmericanFuturesOptionModel.PriceStep(opt.Series.Terms, binding.BaseFutures, sigmaStressed, binding.DiscountToExpiry, At, Crr)!.Value.ToExact();
        Equal(expectedStep.ToString(), stressedSM.DeclaredPriceSteps[futureInput].ToString(), "exact refreshed CRR step under sticky-moneyness curve stress");
    }

    private static void PnlExplainFixedMoneynessVsFixedStrike()
    {
        // Opening close at F_open = 3.20 with smile sigma_hat(k) = 0.42 - 0.35*k + 0.45*k^2.
        // Closing close at F_close = 3.30 (same calendar time or 1-day move; we use same expiry time offset by small delta so time decay is isolated).
        // Case 1: Pure smile slide! Closing market vol moves EXACTLY along the opening smile: sigma_close = sigma_open + sigma_hat_open(k_close) - sigma_hat_open(k_open).
        var openingChain = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation,
            futuresPrice: "3.2", at: At, heldIndices: [4]); // K = 3.50 call (remains Call at both F=3.20 and F=3.30)
        var opt = openingChain.HeldOptions[0];
        var openBinding = openingChain.Bindings[opt.Id];
        var openExpiry = openingChain.Surface.Result.Expiries.Single(e => e.ExpiryAt == Expiry);
        var openVolInput = openingChain.Prepare(VolSurfaceDynamics.StickyMoneynessModel).UnitContracts.Single().Volatility.Single();

        var fClose = L("3.3");
        var strike = LatticeDecimal.From(opt.Series.Terms.Strike);
        var slide = Model.Evaluate(openExpiry.Parameters!, (strike / fClose).Ln()) - Model.Evaluate(openExpiry.Parameters!, (strike / openingChain.BaseFutures).Ln());
        var sigmaOpen = openBinding.Calibration.AnchorVolatility!.Value;
        var pureSlideSigmaClose = sigmaOpen + slide;

        // Verify VolSurfaceTransport.VolatilityMovement directly for both dynamics!
        var mvSM = VolSurfaceTransport.VolatilityMovement("vol_0", openVolInput, pureSlideSigmaClose, fClose, VolSurfaceDynamics.StickyMoneynessModel);
        var mvSS = VolSurfaceTransport.VolatilityMovement("vol_0", openVolInput, pureSlideSigmaClose, fClose, VolSurfaceDynamics.StickyStrike);
        Equal("0", mvSM.EffectiveChange!, "pure smile slide has zero fixed-moneyness vol change");
        Equal(slide.ToString(), mvSM.SmileSlide!, "smile slide recorded");
        Equal(slide.ToString(), mvSS.EffectiveChange!, "sticky strike records full strike vol change");

        // Now add an explicit +0.02 parallel smile shift ON TOP of the smile slide: sigma_close = sigma_open + slide + 0.02!
        var shiftedSigmaClose = pureSlideSigmaClose + L("0.02");
        var mvSMShifted = VolSurfaceTransport.VolatilityMovement("vol_0", openVolInput, shiftedSigmaClose, fClose, VolSurfaceDynamics.StickyMoneynessModel);
        var mvSSShifted = VolSurfaceTransport.VolatilityMovement("vol_0", openVolInput, shiftedSigmaClose, fClose, VolSurfaceDynamics.StickyStrike);
        Equal("0.02", mvSMShifted.EffectiveChange!, "fixed-moneyness vol change isolates pure +0.02 smile shift");
        Equal((slide + L("0.02")).ToString(), mvSSShifted.EffectiveChange!, "fixed-strike vol change includes slide + 0.02");

        // Run full TradingPnlAttribution.Explain with OpeningGreeksWithVolatility for both sticky strike and sticky moneyness!
        var closingChain = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation,
            futuresPrice: "3.3", at: At, heldIndices: [4], overrideVol: (opt.Series.Key.Code, shiftedSigmaClose));
        var openPrepSM = openingChain.Prepare(VolSurfaceDynamics.StickyMoneynessModel);
        var openPrepSS = openingChain.Prepare(VolSurfaceDynamics.StickyStrike);
        var closePrep = closingChain.Prepare(VolSurfaceDynamics.StickyMoneynessModel);

        // Compute opening finite differences (price axis + single-series vol axis) under both dynamics, using both absolute and relative vol bumps!
        var priceAxis = new ConnectedSensitivityAxis("price_0", new PriceSensitivityInput(openingChain.FuturesBump(D("0.02"))),
            new FiniteDifferenceTolerance(D("0.001"), D("0.05")), new FiniteDifferenceTolerance(D("0.001"), D("0.1")));
        var absVolAxis = new ConnectedSensitivityAxis("vol_0",
            new VolatilitySensitivityInput([new VolatilityWeight(openVolInput.Id, D("1"))], D("0.01"), VolatilitySensitivityInput.Convention),
            new FiniteDifferenceTolerance(D("0.001"), D("0.05")), new FiniteDifferenceTolerance(D("0.001"), D("0.1")));
        var relVolAxis = new ConnectedSensitivityAxis("vol_0",
            new RelativeVolatilitySensitivityInput(openVolInput.Id, D("0.05"), RelativeVolatilitySensitivityInput.Convention),
            new FiniteDifferenceTolerance(D("0.001"), D("0.05")), new FiniteDifferenceTolerance(D("0.001"), D("0.1")));

        var fdSM = RiskEngine.CalculateFiniteDifferences(openPrepSM,
            new ConnectedFiniteDifferenceRequest(ConnectedFiniteDifferenceRequest.HalfNominalDouble, [priceAxis, absVolAxis], []),
            RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var fdSMRel = RiskEngine.CalculateFiniteDifferences(openPrepSM,
            new ConnectedFiniteDifferenceRequest(ConnectedFiniteDifferenceRequest.HalfNominalDouble, [priceAxis, relVolAxis], []),
            RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var fdSS = RiskEngine.CalculateFiniteDifferences(openPrepSS,
            new ConnectedFiniteDifferenceRequest(ConnectedFiniteDifferenceRequest.HalfNominalDouble, [priceAxis, absVolAxis], []),
            RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);

        var runSM = PnlGreekRun.Capture(openPrepSM, fdSM);
        var runSMRel = PnlGreekRun.Capture(openPrepSM, fdSMRel);
        var runSS = PnlGreekRun.Capture(openPrepSS, fdSS);

        var openPointSM = runSM.OpeningPoint([], PnlAccountingCoverage.Complete);
        var openPointSMRel = runSMRel.OpeningPoint([], PnlAccountingCoverage.Complete);
        var openPointSS = runSS.OpeningPoint([], PnlAccountingCoverage.Complete);
        var closePoint = RiskEngine.CaptureAccounting(closePrep, CancellationToken.None) with { At = CloseAt };

        var acctSM = TradingPnlAccounting.Compare(openPointSM, closePoint, TradingPnlAccounting.Version1);
        var acctSMRel = TradingPnlAccounting.Compare(openPointSMRel, closePoint, TradingPnlAccounting.Version1);
        var acctSS = TradingPnlAccounting.Compare(openPointSS, closePoint, TradingPnlAccounting.Version1);

        var priceMove = new PnlFactorMovement("price_0", PriceUnit, D("0.1"));
        var reportSM = TradingPnlAttribution.Explain(acctSM, [runSM], [priceMove], [mvSMShifted], TradingPnlAttribution.OpeningGreeksWithVolatility);
        var reportSMRel = TradingPnlAttribution.Explain(acctSMRel, [runSMRel], [priceMove], [mvSMShifted], TradingPnlAttribution.OpeningGreeksWithVolatility);
        var reportSS = TradingPnlAttribution.Explain(acctSS, [runSS], [priceMove], [mvSSShifted], TradingPnlAttribution.OpeningGreeksWithVolatility);

        // Verify pure-smile-slide case produces exact 0 fixed-moneyness vega P&L and tiny residual!
        var pureSlideCloseChain = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.ModelContinuation,
            futuresPrice: "3.3", at: At, heldIndices: [4], overrideVol: (opt.Series.Key.Code, pureSlideSigmaClose));
        var pureSlideClosePoint = RiskEngine.CaptureAccounting(pureSlideCloseChain.Prepare(VolSurfaceDynamics.StickyMoneynessModel), CancellationToken.None) with { At = CloseAt };
        var pureSlideAcct = TradingPnlAccounting.Compare(openPointSM, pureSlideClosePoint, TradingPnlAccounting.Version1);
        var pureSlideReport = TradingPnlAttribution.Explain(pureSlideAcct, [runSM], [priceMove], [mvSM], TradingPnlAttribution.OpeningGreeksWithVolatility);
        var pureSlideVega = TradingPnlAttribution.Effect(pureSlideReport.Positions, RiskEngine.CentralVega);
        Equal("0", pureSlideVega.Amount!.ToExactString(), "pure smile slide fixed-moneyness vega P&L is exactly zero");
        // Residual on pure smile slide should be tiny (< 1% of total value movement) because sticky-moneyness delta+gamma capture the skew slide!
        var pureSlidePos = pureSlideReport.Positions.Single();
        var moveAbs = Abs(L(pureSlidePos.Accounting.ValueMovement.ToExactString()));
        var residAbs = Abs(L(pureSlidePos.ResidualValueMovement.ToExactString()));
        if (residAbs.CompareTo(moveAbs * L("0.01")) >= 0)
            throw new Exception($"Expected sticky-moneyness delta+gamma to explain >99% of pure smile-slide P&L; move={moveAbs}, residual={residAbs}");

        // Verify shifted case: both sticky-strike and sticky-moneyness explain the total move (with tiny residual),
        // sticky-moneyness delta + fixed-moneyness vega agrees closely with sticky-strike delta + fixed-strike vega (no double counting!),
        // and absolute vs relative vol bump sampling agree tightly on fixed-moneyness vega P&L!
        var smDelta = TradingPnlAttribution.Effect(reportSM.Positions, RiskEngine.CentralDelta).Amount!;
        var smVega = TradingPnlAttribution.Effect(reportSM.Positions, RiskEngine.CentralVega).Amount!;
        var smRelVega = TradingPnlAttribution.Effect(reportSMRel.Positions, RiskEngine.CentralVega).Amount!;
        var ssDelta = TradingPnlAttribution.Effect(reportSS.Positions, RiskEngine.CentralDelta).Amount!;
        var ssVega = TradingPnlAttribution.Effect(reportSS.Positions, RiskEngine.CentralVega).Amount!;

        // Check measure naming on contributions!
        Equal("sticky_moneyness_delta", reportSM.Positions.Single().Contributions.Single(c => c.Formula == RiskEngine.CentralDelta).Measure!, "SM delta contribution measure");
        Equal("sticky_moneyness_gamma", reportSM.Positions.Single().Contributions.Single(c => c.Formula == RiskEngine.CentralGamma).Measure!, "SM gamma contribution measure");
        Equal("fixed_moneyness_vega", reportSM.Positions.Single().Contributions.Single(c => c.Formula == RiskEngine.CentralVega).Measure!, "SM vega contribution measure");
        Equal("sticky_strike_delta", reportSS.Positions.Single().Contributions.Single(c => c.Formula == RiskEngine.CentralDelta).Measure!, "SS delta contribution measure");
        Equal("fixed_strike_vega", reportSS.Positions.Single().Contributions.Single(c => c.Formula == RiskEngine.CentralVega).Measure!, "SS vega contribution measure");

        // Relative-bump vega P&L agrees closely with absolute-bump vega P&L.
        WithinMoney(smRelVega, smVega, D("0.5"), "relative vs absolute bump vega P&L agreement");

        // No double counting: (SM delta + SM vega) ≈ (SS delta + SS vega) while SM delta > SS delta and SM vega < SS vega!
        if (smDelta.CompareTo(ssDelta) <= 0)
            throw new Exception($"Expected sticky-moneyness delta P&L ({smDelta.ToExactString()}) > sticky-strike delta P&L ({ssDelta.ToExactString()}) under negative skew & F up.");
        if (smVega.CompareTo(ssVega) >= 0)
            throw new Exception($"Expected fixed-moneyness vega P&L ({smVega.ToExactString()}) < fixed-strike vega P&L ({ssVega.ToExactString()}) so skew slide is not double-counted.");
        WithinMoney(smDelta.Add(smVega), ssDelta.Add(ssVega), D("5"), "first-order delta+vega reconciliation without double counting");

        // Wing refusal in P&L volatility movement when closing futures crosses outermost fitted strike under refuse wing rule!
        var refuseChain = SyntheticChain.Create(FuturesOptionTerms.European, Black76, VolTransportWingRules.Refuse, futuresPrice: "3.2", at: At, heldIndices: [0]);
        var refuseVolInput = refuseChain.Prepare(VolSurfaceDynamics.StickyMoneynessModel).UnitContracts.Single().Volatility.Single();
        Refused("vol_dynamics_wing_refused", () =>
            VolSurfaceTransport.VolatilityMovement("vol_0", refuseVolInput, L("0.5"), L("3.3"), VolSurfaceDynamics.StickyMoneynessModel));
    }

    private sealed class SyntheticChain
    {
        public CurveBuild Basis { get; }
        public MarketSnapshot Snapshot { get; }
        public CurveModel ModelInstance { get; }
        public BoundVolSurface Surface { get; }
        public ImmutableDictionary<Guid, FuturesOptionMarketBinding> Bindings { get; }
        public FuturesOptionInstrument[] HeldOptions { get; }
        public FuturesOptionInstrument? GapOption { get; }
        public CurveRequest FuturesRequest { get; }
        public LatticeDecimal BaseFutures { get; }
        private readonly ImmutableDictionary<Guid, FuturesOptionMarketBinding> heldIvBindings;
        private readonly ExplicitDiscounting discount = new(D("1"), DiscountFactorSource.Undiscounted);

        private SyntheticChain(CurveBuild basis, MarketSnapshot snapshot, CurveModel model, BoundVolSurface surface,
            ImmutableDictionary<Guid, FuturesOptionMarketBinding> bindings,
            ImmutableDictionary<Guid, FuturesOptionMarketBinding> heldIvBindings,
            FuturesOptionInstrument[] heldOptions, FuturesOptionInstrument? gapOption, CurveRequest futuresRequest, LatticeDecimal baseFutures)
        {
            Basis = basis; Snapshot = snapshot; ModelInstance = model; Surface = surface;
            Bindings = bindings; this.heldIvBindings = heldIvBindings;
            HeldOptions = heldOptions; GapOption = gapOption; FuturesRequest = futuresRequest; BaseFutures = baseFutures;
        }

        public ConnectedRiskBump FuturesBump(ExactDecimal size) =>
            new(CurveShockCoordinate.MarketQuote, new ContractCurveTarget(FuturesRequest.Curve, FuturesRequest.Contract),
                PriceUnit, size, ConnectedRiskBump.Convention);

        public PreparedConnectedPortfolioRisk Prepare(string? volatilityDynamics, bool includeGapHolding = false)
        {
            var opts = includeGapHolding && GapOption is not null ? HeldOptions.Append(GapOption).ToArray() : HeldOptions;
            var bookId = Guid.Parse("50000000-0000-0000-0000-000000000001");
            var trades = opts.Select((o, idx) => new Trade(
                Guid.Parse($"60000000-0000-0000-0000-{idx + 1:000000000000}"),
                bookId,
                [new TradeInstrument(Guid.Parse($"70000000-0000-0000-0000-{idx + 1:000000000000}"), o, new Quantity(D("1"), Lot))])).ToImmutableArray();
            var portfolio = ValuationPortfolio.FromTrades(trades,
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
                {
                    OptionBindings = opts.ToImmutableDictionary(o => o.Id, o => Bindings[o.Id]),
                    AccountingFacts = trades.SelectMany(t => t.Instruments.Select(i => (
                        Key: new MeasureBinding(t.Id, i.Id),
                        Facts: new BindingAccountingFacts(new(t.Id, i.Id, t.BookId), Snapshot.Knowledge!.ContextId, Snapshot.Knowledge.KnownAt, []))))
                        .ToImmutableDictionary(p => p.Key, p => p.Facts),
                });
            var scenario = ConnectedScenario.Base(Basis.Connected.Scenario.Plan, volatilityDynamics: volatilityDynamics);
            var valuation = Basis.Connected.WithScenario(scenario);
            return RiskEngine.PrepareConnected(valuation, Basis.PricingBindings, [portfolio], Basis);
        }

        public PreparedConnectedPortfolioRisk PrepareHeldIv(string? volatilityDynamics)
        {
            var bookId = Guid.Parse("50000000-0000-0000-0000-000000000001");
            var o = HeldOptions[0];
            var trade = new Trade(Guid.Parse("60000000-0000-0000-0000-000000000099"), bookId,
                [new TradeInstrument(Guid.Parse("70000000-0000-0000-0000-000000000099"), o, new Quantity(D("1"), Lot))]);
            var portfolio = ValuationPortfolio.FromTrades([trade],
                new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
                { OptionBindings = ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(o.Id, heldIvBindings[o.Id]) });
            var scenario = ConnectedScenario.Base(Basis.Connected.Scenario.Plan, volatilityDynamics: volatilityDynamics);
            var valuation = Basis.Connected.WithScenario(scenario);
            return RiskEngine.PrepareConnected(valuation, Basis.PricingBindings, [portfolio], Basis);
        }

        public static SyntheticChain Create(string exerciseStyle, OptionNumericalPolicy policy, string? transportWingRule,
            string futuresPrice = "3.2", DateTimeOffset? at = null, string smileA = "0.42", string smileB = "-0.35", string smileC = "0.45",
            int[]? heldIndices = null, bool includeGapExpiry = false, (string Code, LatticeDecimal Vol)? overrideVol = null)
        {
            var valAt = at ?? At;
            var f0 = L(futuresPrice);
            var f0Exact = D(futuresPrice);
            var smile = new SmileParameters(L(smileA), L(smileB), L(smileC));
            var strikeTexts = new[] { "2.5", "2.75", "3", "3.25", "3.5", "3.75", "4" };
            var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
            ReferenceKey R(string code) => new(References, code);

            var contracts = new List<MarketContract>();
            var optContractKeys = new List<ContractKey>();
            var futContractKeys = new List<ContractKey>();
            var seriesSpecs = new List<MarketSeries>();
            var observations = new List<SelectedObservation>();
            var options = new List<FuturesOptionInstrument>();
            var futuresSpecs = new List<FuturesSeriesSpecification>();

            var futCurveKey = new CurveKey(Definitions, "ng_fut_settle");
            var optCurveKey = new CurveKey(Definitions, "on_opt_settle");
            var futQuoteDef = new QuoteSpecification(Quote, QuoteKind.Outright, Usd, Mmbtu, D("1"), D("0.001"), D("0.001"), D("0"), D("1000"));
            var optQuoteDef = new QuoteSpecification(R("on_quote"), QuoteKind.Outright, Usd, Mmbtu, D("1"), D("0.0001"), D("0.0001"), D("0"), D("1000"));

            var futContractId = Guid.Parse("40000000-0000-0000-0000-000000000001");
            var futContractKey = new ContractKey(Definitions, futContractId);
            var futSeriesId = Guid.Parse("41000000-0000-0000-0000-000000000001");
            futContractKeys.Add(futContractKey);
            contracts.Add(new MarketContract(futContractKey, ContractKind.Future, new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), Expiry.AddDays(3), UnderlyingSeries));
            futuresSpecs.Add(new FuturesSeriesSpecification(UnderlyingSeries, Mmbtu, Usd, D("1"), D("0.001"), R("hub"), R("uniform"),
                new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), Expiry.AddDays(3), Mmbtu, D("10000"), LotBasis.FixedTotal, valAt.AddDays(-30), "physical"));
            seriesSpecs.Add(new MarketSeries(new SeriesKey(Definitions, futSeriesId), futContractKey, Quote, null));
            observations.Add(new SelectedObservation(new InputKey(new SeriesKey(Definitions, futSeriesId), InputUse.Variable),
                new MarketObservation(new ObservationKey(Definitions.CatalogId, Guid.Parse("42000000-0000-0000-0000-000000000001")),
                    new SeriesKey(Definitions, futSeriesId), R("exchange"), ObservationRole.DailySettlement, PublicationState.Final, valAt, f0Exact)));

            var isEuropean = exerciseStyle == FuturesOptionTerms.European;
            for (var i = 0; i < strikeTexts.Length; i++)
            {
                var kStrike = D(strikeTexts[i]);
                var right = LatticeDecimal.From(kStrike).CompareTo(f0) < 0 ? OptionRight.Put : OptionRight.Call;
                var code = $"on_sep26_{strikeTexts[i].Replace(".", "_")}_{(right == OptionRight.Put ? "p" : "c")}";
                var kLog = (LatticeDecimal.From(kStrike) / f0).Ln();
                var targetVol = overrideVol is { } ov && ov.Code == code ? ov.Vol : Model.Evaluate(smile, kLog);
                var terms = new FuturesOptionTerms(right, kStrike, Expiry, exerciseStyle, "exercise_into_future");
                var rawPrice = FuturesOptionModels.UnitPrice(terms, f0, targetVol, L("1"), valAt, policy, CancellationToken.None).ToExact();
                var settle = ExactDecimal.FromScaled((rawPrice.ScaledValue / 100_000_000_000_000L) * 100_000_000_000_000L);
                if (settle.CompareTo(D("0.001")) < 0) settle = D("0.001");

                var spec = new FuturesOptionSeriesSpecification(R(code), Product, UnderlyingSeries, terms, D("10000"), Usd, Lot, D("0.0001"),
                    "synthetic_auto_exercise_v1", !isEuropean, isEuropean ? null : Expiry.AddHours(-2), FuturesOptionInstrument.PremiumPaidUpFront);
                var opt = new FuturesOptionInstrument(spec);
                options.Add(opt);

                var cId = Guid.Parse($"40000000-0000-0000-0001-{i + 1:000000000000}");
                var sId = Guid.Parse($"41000000-0000-0000-0001-{i + 1:000000000000}");
                var oId = Guid.Parse($"42000000-0000-0000-0001-{i + 1:000000000000}");
                var cKey = new ContractKey(Definitions, cId);
                optContractKeys.Add(cKey);
                contracts.Add(new MarketContract(cKey, ContractKind.FutureOption, new DateOnly(2026, 9, 1), new DateOnly(2026, 10, 1), Expiry, spec.Key));
                seriesSpecs.Add(new MarketSeries(new SeriesKey(Definitions, sId), cKey, R("on_quote"), null));
                observations.Add(new SelectedObservation(new InputKey(new SeriesKey(Definitions, sId), InputUse.Variable),
                    new MarketObservation(new ObservationKey(Definitions.CatalogId, oId), new SeriesKey(Definitions, sId), R("exchange"),
                        ObservationRole.DailySettlement, PublicationState.Final, valAt, settle)));
            }

            FuturesOptionInstrument? gapOpt = null;
            if (includeGapExpiry)
            {
                var gapFutContractId = Guid.Parse("40000000-0000-0000-0002-000000000001");
                var gapFutContractKey = new ContractKey(Definitions, gapFutContractId);
                var gapFutSeriesId = Guid.Parse("41000000-0000-0000-0002-000000000001");
                futContractKeys.Add(gapFutContractKey);
                contracts.Add(new MarketContract(gapFutContractKey, ContractKind.Future, new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), GapExpiry.AddDays(3), GapUnderlyingSeries));
                futuresSpecs.Add(new FuturesSeriesSpecification(GapUnderlyingSeries, Mmbtu, Usd, D("1"), D("0.001"), R("hub"), R("uniform"),
                    new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), GapExpiry.AddDays(3), Mmbtu, D("10000"), LotBasis.FixedTotal, valAt.AddDays(-30), "physical"));
                seriesSpecs.Add(new MarketSeries(new SeriesKey(Definitions, gapFutSeriesId), gapFutContractKey, Quote, null));
                observations.Add(new SelectedObservation(new InputKey(new SeriesKey(Definitions, gapFutSeriesId), InputUse.Variable),
                    new MarketObservation(new ObservationKey(Definitions.CatalogId, Guid.Parse("42000000-0000-0000-0002-000000000001")),
                        new SeriesKey(Definitions, gapFutSeriesId), R("exchange"), ObservationRole.DailySettlement, PublicationState.Final, valAt, f0Exact)));

                var gapStrikes = new[] { "3", "3.25", "3.5" };
                for (var j = 0; j < gapStrikes.Length; j++)
                {
                    var kStrike = D(gapStrikes[j]);
                    var right = LatticeDecimal.From(kStrike).CompareTo(f0) < 0 ? OptionRight.Put : OptionRight.Call;
                    var code = $"on_oct26_{gapStrikes[j].Replace(".", "_")}_{(right == OptionRight.Put ? "p" : "c")}";
                    var terms = new FuturesOptionTerms(right, kStrike, GapExpiry, exerciseStyle, "exercise_into_future");
                    var rawPrice = FuturesOptionModels.UnitPrice(terms, f0, L("0.40"), L("1"), valAt, policy, CancellationToken.None).ToExact();
                    var settle = ExactDecimal.FromScaled((rawPrice.ScaledValue / 100_000_000_000_000L) * 100_000_000_000_000L);
                    var spec = new FuturesOptionSeriesSpecification(R(code), Product, GapUnderlyingSeries, terms, D("10000"), Usd, Lot, D("0.0001"),
                        "synthetic_auto_exercise_v1", !isEuropean, isEuropean ? null : GapExpiry.AddHours(-2), FuturesOptionInstrument.PremiumPaidUpFront);
                    var opt = new FuturesOptionInstrument(spec);
                    if (j == 1) gapOpt = opt;
                    options.Add(opt);

                    var cId = Guid.Parse($"40000000-0000-0000-0003-{j + 1:000000000000}");
                    var sId = Guid.Parse($"41000000-0000-0000-0003-{j + 1:000000000000}");
                    var oId = Guid.Parse($"42000000-0000-0000-0003-{j + 1:000000000000}");
                    var cKey = new ContractKey(Definitions, cId);
                    optContractKeys.Add(cKey);
                    contracts.Add(new MarketContract(cKey, ContractKind.FutureOption, new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 1), GapExpiry, spec.Key));
                    seriesSpecs.Add(new MarketSeries(new SeriesKey(Definitions, sId), cKey, R("on_quote"), null));
                    observations.Add(new SelectedObservation(new InputKey(new SeriesKey(Definitions, sId), InputUse.Variable),
                        new MarketObservation(new ObservationKey(Definitions.CatalogId, oId), new SeriesKey(Definitions, sId), R("exchange"),
                            ObservationRole.DailySettlement, PublicationState.Final, valAt, settle)));
                }
            }

            Curve Direct(CurveKey key, ReferenceKey quote, ImmutableArray<ContractKey> members) =>
                new(key, quote, R("hub"), R("uniform"), new(SettlementKind.FutureSeries, null, null), CurveRule.Direct,
                    members, [], ObservationRole.DailySettlement, R("exchange"), null);
            var curveModel = new CurveModel(Definitions, References,
                [new(Mmbtu, R("gas"), R("energy_basis"), R("mmbtu_unit"), R("energy")),
                 new(Lot, R("gas"), R("contract_basis"), R("contract_unit"), R("count"))],
                [futQuoteDef, optQuoteDef],
                [.. contracts],
                [Direct(futCurveKey, Quote, [.. futContractKeys]), Direct(optCurveKey, R("on_quote"), [.. optContractKeys])],
                [.. futuresSpecs], [], [.. seriesSpecs]);
            var snapshot = new MarketSnapshot(Guid.Parse("43000000-0000-0000-0000-000000000001"), Definitions, valAt, valAt,
                InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering, [.. observations])
                .WithKnowledge(Guid.Parse("44000000-0000-0000-0000-000000000001"), valAt);

            var requests = options.SelectMany(o =>
            {
                var (u, s) = FuturesOptionPricing.Requests(curveModel, o.Series, FuturesOptionPricing.DailySettlement);
                return new[] { u, s };
            }).Distinct().ToImmutableArray();
            var basis = curveModel.Build(snapshot, requests);
            var heldIv = options.ToImmutableDictionary(o => o.Id,
                o => FuturesOptionPricing.Prepare(o, basis, snapshot, discount, FuturesOptionPricing.DailySettlement, policy, true, CancellationToken.None));

            // If overrideVol is supplied for one series, use exact solved vols for others and exact overrideVol for that series
            // (with settlement already priced at overrideVol above, heldIv already solves to overrideVol within half tick; for exact P&L vol equality we record exact solved vol).
            var builtValues = basis.Values.ToDictionary(v => v.Request);
            var obsIds = options.SelectMany(o =>
            {
                var b = heldIv[o.Id];
                return builtValues[b.Underlying].Lineage.Select(x => x.Id).Concat(builtValues[b.Settlement].Lineage.Select(x => x.Id));
            }).ToImmutableHashSet();

            var expiries = options.GroupBy(o => (o.Series.Terms.ExpiryAt, o.Series.UnderlyingSeries.Code)).Select(g =>
            {
                var b = heldIv[g.First().Id];
                return new SurfaceExpiryInput(g.Key.ExpiryAt, g.Key.Code, b.BaseFutures) { DiscountToExpiry = b.DiscountToExpiry };
            }).ToImmutableArray();
            var surfSeries = options.Select(o =>
            {
                var b = heldIv[o.Id];
                var vol = overrideVol is { } ov && ov.Code == o.Series.Key.Code ? ov.Vol : b.Calibration.AnchorVolatility!.Value;
                return new SurfaceSeries(o.Series.Key.Code, o.Series.Terms.Right, o.Series.Terms.Strike, o.Series.Terms.ExpiryAt,
                    o.Series.UnderlyingSeries.Code, b.BaseSettlement.ToExact(), FuturesOptionPricing.SolvedMode, vol);
            }).ToImmutableArray();
            var surfResult = VolSurfaces.Build(Model, expiries, surfSeries, D("0.25")) with
            {
                PlotInputs = new SurfacePlotInputs("USD/MMBtu", policy.Id, "log_moneyness", "exact"),
            };
            var anchorRef = new VolSurfaceAnchorRef(Guid.Parse("45000000-0000-0000-0000-000000000001"),
                Guid.Parse("46000000-0000-0000-0000-000000000001"), 1, Guid.Parse("47000000-0000-0000-0000-000000000001"));
            var boundSurface = new BoundVolSurface(anchorRef, Product.Code, Model.Id, policy.Id, valAt, surfResult, obsIds, false)
            {
                TransportWingRule = transportWingRule,
            };

            var surfaceBindings = options.ToImmutableDictionary(o => o.Id,
                o => FuturesOptionPricing.PrepareFromSurface(o, basis, snapshot, discount, FuturesOptionPricing.DailySettlement, policy, true, boundSurface, CancellationToken.None));

            var mainOptions = options.Where(o => o.Series.Terms.ExpiryAt == Expiry).ToArray();
            var chosen = heldIndices is null ? [mainOptions[1], mainOptions[3], mainOptions[5]] : heldIndices.Select(i => mainOptions[i]).ToArray();
            var futReq = new CurveRequest(futCurveKey, futContractKey);
            return new SyntheticChain(basis, snapshot, curveModel, boundSurface, surfaceBindings, heldIv, chosen, gapOpt, futReq, f0);
        }
    }

    private static ExactDecimal D(string value) => ExactDecimal.Parse(value);
    private static LatticeDecimal L(string value) => LatticeDecimal.Parse(value);
    private static LatticeDecimal Abs(LatticeDecimal value) => LatticeDecimal.Max(value, L("0") - value);
    private static void Within(LatticeDecimal actual, LatticeDecimal expected, LatticeDecimal tolerance, string label)
    {
        if (Abs(actual - expected).CompareTo(tolerance) > 0)
            throw new Exception($"{label}: expected {expected} within {tolerance}; got {actual}.");
    }
    private static void WithinMoney(ExactMoney actual, ExactMoney expected, ExactDecimal tolerance, string label)
    {
        var diff = actual.Subtract(expected);
        var zero = ExactMoney.Parse("0", actual.Currency);
        var abs = diff.CompareTo(zero) < 0 ? diff.Scale(D("-1")) : diff;
        var limit = ExactMoney.FromMoney(new Money(tolerance, actual.Currency));
        if (abs.CompareTo(limit) > 0)
            throw new Exception($"{label}: expected {expected.ToExactString()} within {tolerance}; got {actual.ToExactString()}.");
    }
    private static void Equal(string expected, string actual, string label)
    {
        if (actual != expected) throw new Exception($"{label}: expected '{expected}', got '{actual}'.");
    }
    private static void Refused(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        catch (MarketDataException error) { throw new Exception($"Expected '{code}', got '{error.Code}': {error.Message}"); }
        throw new Exception($"Expected refusal '{code}', but operation succeeded.");
    }
    private static void Check(string label, Action run) { run(); Console.WriteLine($"PASS {label}"); }
}
