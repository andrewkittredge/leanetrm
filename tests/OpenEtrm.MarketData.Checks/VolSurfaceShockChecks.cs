using System.Collections.Immutable;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;
using Market = FuturesOptionChecks.OptionMarket;

// Increment 4 (D512 / D517): parallel absolute & relative volatility surface shocks,
// non-commuting layered exact shifts, PriceSteps refresh under volatility layers,
// portfolio vega & relativeVega in RiskEngine.CalculateExact, D408 single-axis
// dual-measure option analytics without doubling tree prices, and backward-compatible JSON.
internal static class VolSurfaceShockChecks
{
    private static readonly OptionNumericalPolicy Crr = OptionNumericalPolicies.Require(OptionNumericalPolicies.CoxRossRubinstein);
    private static readonly OptionNumericalPolicy Black76 = OptionNumericalPolicies.Require(OptionNumericalPolicies.Black76);
    private static readonly IVolModel Model = VolModels.Require(VolModels.QuadraticLogMoneyness);

    internal static void Run()
    {
        Check("relative default shock accepts exact half-divisible (0, 0.5) and refuses boundaries", RelativeDefaultShockBounds);
        Check("non-commuting layered additive and multiplicative shifts fold root to leaf in exact SignedRatio", LayeredNonCommutingShifts);
        Check("same layer double-shift, non-positive surface shift, and undeclared surface are refused", ShiftValidationAndRefusals);
        Check("RiskEngine.WithLayer re-resolves DeclaredPriceSteps under volatility layers", PriceStepsRefreshUnderVolatilityLayers);
        Check("RiskEngine.CalculateExact evaluates parallel absolute (vega) and relative (relativeVega) with unit reuse", PortfolioVegaAndRelativeVega);
        Check("European Black-76 book matches direct parallel absolute and relative vega", EuropeanPortfolioVegaAndRelativeVega);
        Check("D408 option analytics produce vega and relativeVega from one parallel axis under absolute and relative defaults without doubling trees", D408SingleAxisDualMeasures);
        Check("pre-0470 stored surface JSON without volatilityBumpBasis or relativeVega deserializes cleanly", BackwardCompatibleSurfaceJson);
        Console.WriteLine("Vol surface shock checks passed.");
    }

    private static void RelativeDefaultShockBounds()
    {
        var fivePct = new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.0500").Normalize();
        Equal(VolSurfaceShockDefault.Relative, fivePct.Basis, "basis");
        Equal("0.05", fivePct.Amount!, "normalized relative amount");
        Equal("0.000000000000000002", new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.000000000000000002").Size().ToString(), "min relative");
        Equal("0.499999999999999998", new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.499999999999999998").Size().ToString(), "max relative");

        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "-0.05").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.5").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.75").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, "0.000000000000000001").Normalize());
        Refused("vol_surface_shock_default", () => new VolSurfaceShockDefault(VolSurfaceShockDefault.Relative, null).Normalize());
    }

    private static void LayeredNonCommutingShifts()
    {
        var surfaceId = Guid.NewGuid();
        var vol = new VolatilityInput(Guid.NewGuid(), "0.2", VolatilityInput.Annualized) { SurfaceId = surfaceId };
        JointScenarioRiskChecks.Fixture? f = null;
        f = new JointScenarioRiskChecks.Fixture((x, _) => x, "1",
            contextualPrice: c => ExactMoney.Parse(c.Volatility(vol.Id).Format(18, MidpointRounding.ToEven), f!.Unit.Currency),
            volatility: [vol]);

        // Layer 1: +0.05 absolute -> 0.25; Layer 2: * 1.2 (+0.2 relative) -> 0.30
        var addThenMul = RiskEngine.WithLayer(
            RiskEngine.WithLayer(f.Prepared, [], null, [new VolatilityShift(surfaceId, D("0.05"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]),
            [], null, [new VolatilityShift(surfaceId, D("0.2"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]);

        // Layer 1: * 1.2 (+0.2 relative) -> 0.24; Layer 2: +0.05 absolute -> 0.29
        var mulThenAdd = RiskEngine.WithLayer(
            RiskEngine.WithLayer(f.Prepared, [], null, [new VolatilityShift(surfaceId, D("0.2"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]),
            [], null, [new VolatilityShift(surfaceId, D("0.05"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]);

        var v1 = RiskEngine.CalculateExact(addThenMul, [], RiskEngine.ExactNumericalPolicy).Groups.Single().BaseValues.Single().Value;
        var v2 = RiskEngine.CalculateExact(mulThenAdd, [], RiskEngine.ExactNumericalPolicy).Groups.Single().BaseValues.Single().Value;
        Equal("0.3", v1.ToExactString(), "additive then multiplicative");
        Equal("0.29", v2.ToExactString(), "multiplicative then additive");

        // Distinct scenario IDs for parallel vs direct shifts with the same GUID and shift size.
        var directShift = new VolatilityShift(vol.Id, D("0.05"), VolatilityShift.ParentAdditive);
        var parallelSameGuid = new VolatilityShift(vol.Id, D("0.05"), VolatilityShift.ParentAdditive) { ParallelSurface = true };
        var sDirect = f.Prepared.Scenario.WithLayer([], null, [directShift]);
        var sParallel = f.Prepared.Scenario.WithLayer([], null, [parallelSameGuid]);
        if (sDirect.Id == sParallel.Id)
            throw new Exception("Parallel surface shift and direct volatility shift must produce distinct scenario IDs.");
    }

    private static void ShiftValidationAndRefusals()
    {
        var surfaceId = Guid.NewGuid();
        var vol = new VolatilityInput(Guid.NewGuid(), "0.2", VolatilityInput.Annualized) { SurfaceId = surfaceId };
        JointScenarioRiskChecks.Fixture? f = null;
        f = new JointScenarioRiskChecks.Fixture((x, _) => x, "1",
            contextualPrice: c => ExactMoney.Parse(c.Volatility(vol.Id).Format(18, MidpointRounding.ToEven), f!.Unit.Currency),
            volatility: [vol]);

        // ParentMultiplicative with size <= -1 refused at layer admission.
        Refused("scenario_volatility", () => f.Prepared.Scenario.WithLayer([], null,
            [new VolatilityShift(surfaceId, D("-1"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]));
        Refused("scenario_volatility", () => f.Prepared.Scenario.WithLayer([], null,
            [new VolatilityShift(surfaceId, D("-1.2"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]));

        // Same layer targeting the same input both directly and via its surface is refused.
        Refused("scenario_volatility", () => RiskEngine.WithLayer(f.Prepared, [], null,
        [
            new VolatilityShift(vol.Id, D("0.01"), VolatilityShift.ParentAdditive),
            new VolatilityShift(surfaceId, D("0.02"), VolatilityShift.ParentAdditive) { ParallelSurface = true },
        ]));

        // Parallel shift targeting an undeclared surface is refused.
        Refused("risk_dependency", () => RiskEngine.WithLayer(f.Prepared, [], null,
            [new VolatilityShift(Guid.NewGuid(), D("0.01"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]));

        // Parallel shift driving positive vol to zero or negative is refused.
        Refused("scenario_volatility", () => RiskEngine.WithLayer(f.Prepared, [], null,
            [new VolatilityShift(surfaceId, D("-0.2"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]));
        Refused("scenario_volatility", () => RiskEngine.WithLayer(f.Prepared, [], null,
            [new VolatilityShift(surfaceId, D("-0.25"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]));

        // VolatilityInput rejects empty SurfaceId.
        Refused("volatility_input", () => _ = new VolatilityInput(Guid.NewGuid(), "0.2", VolatilityInput.Annualized) { SurfaceId = Guid.Empty });
    }

    private static void PriceStepsRefreshUnderVolatilityLayers()
    {
        var (market, _, _, options, surfaceBindings, anchorRef, prepared, _, _, _, _) = PrepareBoundAmericanPortfolio();
        var futureInput = prepared.Factors.Single(f => f.Input == market.FuturesBump.Input).Input;
        var baseStep = prepared.DeclaredPriceSteps[futureInput];

        // Positive absolute volatility layer (+0.20) increases CRR price step.
        var absUp = RiskEngine.WithLayer(prepared, [], null,
            [new VolatilityShift(anchorRef.SurfaceRevisionId, D("0.2"), VolatilityShift.ParentAdditive) { ParallelSurface = true }]);
        var absUpStep = absUp.DeclaredPriceSteps[futureInput];
        if (absUpStep.CompareTo(baseStep) <= 0)
            throw new Exception($"Expected +0.20 vol layer to enlarge DeclaredPriceStep beyond {baseStep}; got {absUpStep}.");

        // Compare exact recomputed step against direct AmericanFuturesOptionModel.PriceStep for every solved option.
        var expectedMaxAbsUp = options
            .Where(o => surfaceBindings[o.Id].Calibration.AnchorVolatility is not null)
            .Select(o =>
            {
                var b = surfaceBindings[o.Id];
                var stressedVol = b.Calibration.AnchorVolatility!.Value + L("0.2");
                return AmericanFuturesOptionModel.PriceStep(o.Series.Terms, b.BaseFutures, stressedVol, b.DiscountToExpiry, Market.At, Crr)!.Value.ToExact();
            }).Max();
        Equal(expectedMaxAbsUp.ToString(), absUpStep.ToString(), "absolute vol stressed price step");

        // Positive relative volatility layer (+0.50 -> 1.5x vol) also increases DeclaredPriceStep exactly.
        var relUp = RiskEngine.WithLayer(prepared, [], null,
            [new VolatilityShift(anchorRef.SurfaceRevisionId, D("0.5"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]);
        var relUpStep = relUp.DeclaredPriceSteps[futureInput];
        var expectedMaxRelUp = options
            .Where(o => surfaceBindings[o.Id].Calibration.AnchorVolatility is not null)
            .Select(o =>
            {
                var b = surfaceBindings[o.Id];
                SignedRatio.TryParse(b.Calibration.AnchorVolatility!.Value.ToString(), out var r);
                var stressedVol = LatticeDecimal.Parse((r * new SignedRatio(3, 2)).Format(30, MidpointRounding.ToEven));
                return AmericanFuturesOptionModel.PriceStep(o.Series.Terms, b.BaseFutures, stressedVol, b.DiscountToExpiry, Market.At, Crr)!.Value.ToExact();
            }).Max();
        Equal(expectedMaxRelUp.ToString(), relUpStep.ToString(), "relative vol stressed price step");

        // Negative relative volatility layer (-0.25 -> 0.75x vol) shrinks DeclaredPriceStep.
        var relDown = RiskEngine.WithLayer(prepared, [], null,
            [new VolatilityShift(anchorRef.SurfaceRevisionId, D("-0.25"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true }]);
        if (relDown.DeclaredPriceSteps[futureInput].CompareTo(baseStep) >= 0)
            throw new Exception($"Expected -0.25 relative vol layer to shrink DeclaredPriceStep below {baseStep}; got {relDown.DeclaredPriceSteps[futureInput]}.");

        // L10: VolatilityOffset refuses when multiplicative or parallel-surface shifts exist in ancestry.
        Refused("scenario_volatility", () => relDown.Scenario.VolatilityOffset(surfaceBindings[options[0].Id].Id));

        // L8: Chained negative multiplicative shifts that stay > 0 in exact rational arithmetic but underflow to 0
        // at 30-digit LatticeDecimal scale must raise scenario_volatility rather than option_input.
        var tiny = prepared;
        var shrink = new VolatilityShift(anchorRef.SurfaceRevisionId, D("-0.99999999"), VolatilityShift.ParentMultiplicative) { ParallelSurface = true };
        for (var i = 0; i < 3; i++) tiny = RiskEngine.WithLayer(tiny, [], null, [shrink]);
        Refused("scenario_volatility", () => RiskEngine.WithLayer(tiny, [], null, [shrink]));
    }

    private static void PortfolioVegaAndRelativeVega()
    {
        var (market, _, _, options, surfaceBindings, anchorRef, prepared, callTradeId, intrinsicTradeId, book1Id, futureTradeId) =
            PrepareBoundAmericanPortfolio(includeUnaffectedFuture: true);

        // Bump futures price + absolute vol (0.01) + relative vol (0.05) in ONE RiskEngine.CalculateExact run!
        var futureFactor = prepared.Factors.Single(f => f.Input == market.FuturesBump.Input);
        var curveBump = new ConnectedRiskBump(CurveShockCoordinate.MarketQuote,
            new ContractCurveTarget(futureFactor.Curves[0], futureFactor.Contract),
            futureFactor.Unit, D("0.2"), ConnectedRiskBump.Convention);
        var absVolBump = new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Absolute, D("0.01"), ConnectedVolatilityBump.AbsoluteConvention);
        var relVolBump = new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Relative, D("0.05"), ConnectedVolatilityBump.RelativeConvention);

        var run = RiskEngine.CalculateExact(prepared, [curveBump], [absVolBump, relVolBump], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var group = run.Groups[0];
        var futureGroup = run.Groups[1];
        Equal("7", run.Work.ScenarioCount.ToString(), "1 base + 2*1 curve + 2*2 vol = 7 scenarios");
        Equal("1", group.Factors.Length.ToString(), "curve factors");
        Equal("2", group.VolatilityFactors.Length.ToString(), "volatility factors");

        var absFactor = group.VolatilityFactors[0];
        var relFactor = group.VolatilityFactors[1];
        Equal("vega", absFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.Measure, "absolute measure");
        if (absFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.FactorUnit != ScenarioFactorUnit.AnnualizedVolatility)
            throw new Exception("Absolute volatility bump must report AnnualizedVolatility unit.");
        Equal("relativeVega", relFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.Measure, "relative measure");
        if (relFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.FactorUnit != ScenarioFactorUnit.RelativeVolatility)
            throw new Exception("Relative volatility bump must report RelativeVolatility unit.");

        // Check unit reuse: at-intrinsic option in group 0 and unaffected future in group 1 MUST NOT be repriced on vol bumps!
        var solvedUniqueCount = options.Count(o => surfaceBindings[o.Id].Calibration.AnchorVolatility is not null);
        Equal(solvedUniqueCount.ToString(), absFactor.UpWork.UnitPricerCalls.ToString(), "only solved options repriced on abs vol up");
        Equal(solvedUniqueCount.ToString(), absFactor.DownWork.UnitPricerCalls.ToString(), "only solved options repriced on abs vol down");
        Equal(solvedUniqueCount.ToString(), relFactor.UpWork.UnitPricerCalls.ToString(), "only solved options repriced on rel vol up");
        Equal(solvedUniqueCount.ToString(), relFactor.DownWork.UnitPricerCalls.ToString(), "only solved options repriced on rel vol down");
        var fallbackUniqueCount = options.Length - solvedUniqueCount;
        Equal(fallbackUniqueCount.ToString(), absFactor.UpWork.ReusedUnitValues.ToString(), "intrinsic options reused on abs vol up");
        Equal("0", futureGroup.VolatilityFactors[0].UpWork.UnitPricerCalls.ToString(), "unaffected future never repriced on vol bump");
        Equal("1", futureGroup.VolatilityFactors[0].UpWork.ReusedUnitValues.ToString(), "unaffected future reused on vol bump");

        // Independent exact verification of vega and relativeVega on every position!
        var absPosByTrade = absFactor.Positions.ToDictionary(p => p.TradeId);
        var relPosByTrade = relFactor.Positions.ToDictionary(p => p.TradeId);
        // Unaffected future and at-intrinsic option must have exact 0 vega and relativeVega.
        Equal("0", futureGroup.VolatilityFactors[0].Positions.Single(p => p.TradeId == futureTradeId!.Value).Values.Sensitivity.Value.ToExactString(), "future vega is 0");
        Equal("0", futureGroup.VolatilityFactors[1].Positions.Single(p => p.TradeId == futureTradeId!.Value).Values.Sensitivity.Value.ToExactString(), "future relativeVega is 0");
        Equal("0", absPosByTrade[intrinsicTradeId].Values.Sensitivity.Value.ToExactString(), "intrinsic option vega is 0");
        Equal("0", relPosByTrade[intrinsicTradeId].Values.Sensitivity.Value.ToExactString(), "intrinsic option relativeVega is 0");

        // Solved call (trade 1, 2 lots of options[0]): compare against direct CRR tree pricing.
        var callOpt = options[0];
        var callBinding = surfaceBindings[callOpt.Id];
        var iv = callBinding.Calibration.AnchorVolatility!.Value;
        ExactMoney DirectContract(LatticeDecimal vol, string lots) =>
            ExactMoney.FromMoney(new Money(AmericanFuturesOptionModel.UnitPrice(callOpt.Series.Terms, callBinding.BaseFutures, vol,
                callBinding.DiscountToExpiry, Market.At, Crr, CancellationToken.None).ToExact(), callOpt.Currency))
                .Scale(callOpt.Series.Multiplier).Scale(D(lots));

        var expectedAbsUp = DirectContract(iv + L("0.01"), "2");
        var expectedAbsDown = DirectContract(iv - L("0.01"), "2");
        var expectedVega = expectedAbsUp.Subtract(expectedAbsDown).Scale(D("0.01")).DivideBy(D("2")).DivideBy(D("0.01"));
        Equal(expectedVega.ToExactString(), absPosByTrade[callTradeId].Values.Sensitivity.Value.ToExactString(), "exact call vega");

        SignedRatio.TryParse(iv.ToString(), out var ivRatio);
        var upRelVol = LatticeDecimal.Parse((ivRatio * new SignedRatio(105, 100)).Format(30, MidpointRounding.ToEven));
        var downRelVol = LatticeDecimal.Parse((ivRatio * new SignedRatio(95, 100)).Format(30, MidpointRounding.ToEven));
        var expectedRelUp = DirectContract(upRelVol, "2");
        var expectedRelDown = DirectContract(downRelVol, "2");
        var expectedRelVega = expectedRelUp.Subtract(expectedRelDown).Scale(D("0.01")).DivideBy(D("2")).DivideBy(D("0.05"));
        Equal(expectedRelVega.ToExactString(), relPosByTrade[callTradeId].Values.Sensitivity.Value.ToExactString(), "exact call relativeVega");

        // Book totals equal exact sum of position sensitivities.
        var book1PosVegaSum = absFactor.Positions.Where(p => p.BookId == book1Id)
            .Aggregate(ExactMoney.Parse("0", callOpt.Currency), (acc, p) => acc.Add(p.Values.Sensitivity.Value));
        Equal(book1PosVegaSum.ToExactString(), absFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.Value.ToExactString(), "book1 vega sum");

        var book1PosRelVegaSum = relFactor.Positions.Where(p => p.BookId == book1Id)
            .Aggregate(ExactMoney.Parse("0", callOpt.Currency), (acc, p) => acc.Add(p.Values.Sensitivity.Value));
        Equal(book1PosRelVegaSum.ToExactString(), relFactor.Totals.Single(t => t.BookId == book1Id).Values.Sensitivity.Value.ToExactString(), "book1 relativeVega sum");

        // Vol-only run (empty curve bumps) succeeds cleanly.
        var volOnly = RiskEngine.CalculateExact(prepared, [], [relVolBump], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Books);
        Equal("3", volOnly.Work.ScenarioCount.ToString(), "vol-only scenario count");
        Equal("0", volOnly.Groups[0].Factors.Length.ToString(), "vol-only has 0 curve factors");
        Equal("1", volOnly.Groups[0].VolatilityFactors.Length.ToString(), "vol-only has 1 vol factor");

        // Validation refusals on ConnectedVolatilityBump.
        Refused("risk_bump", () => RiskEngine.CalculateExact(prepared, [], [absVolBump, absVolBump], RiskEngine.ExactNumericalPolicy));
        Refused("risk_bump", () => RiskEngine.CalculateExact(prepared, [],
            [new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Absolute, D("0"), ConnectedVolatilityBump.AbsoluteConvention)], RiskEngine.ExactNumericalPolicy));
        Refused("risk_bump", () => RiskEngine.CalculateExact(prepared, [],
            [new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Relative, D("1"), ConnectedVolatilityBump.RelativeConvention)], RiskEngine.ExactNumericalPolicy));
        Refused("risk_bump", () => RiskEngine.CalculateExact(prepared, [],
            [new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Relative, D("0.05"), ConnectedVolatilityBump.AbsoluteConvention)], RiskEngine.ExactNumericalPolicy));
        Refused("risk_dependency", () => RiskEngine.CalculateExact(prepared, [],
            [new ConnectedVolatilityBump(Guid.NewGuid(), VolSurfaceShockDefault.Absolute, D("0.01"), ConnectedVolatilityBump.AbsoluteConvention)], RiskEngine.ExactNumericalPolicy));
    }

    private static void EuropeanPortfolioVegaAndRelativeVega()
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("0.999"), DiscountFactorSource.Explicit);
        var options = new[] { market.EuropeanOption(11), market.EuropeanOption(12) };
        var requests = options.SelectMany(o =>
        {
            var (u, s) = FuturesOptionPricing.Requests(model, o.Series, FuturesOptionPricing.DailySettlement);
            return new[] { u, s };
        }).Distinct().ToImmutableArray();
        var basis = model.Build(source, requests);
        var heldBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, CancellationToken.None));
        var boundSurface = BuildBoundSurface(options, heldBindings, basis, source, Black76, out var anchorRef);
        var surfaceBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.PrepareFromSurface(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, boundSurface, CancellationToken.None));

        var trade0 = Market.Holding(1, 1, options[0], "3");
        var trade1 = Market.Holding(2, 1, options[1], "-1");
        ImmutableArray<Trade> trades = [trade0, trade1];
        var portfolio = ValuationPortfolio.FromTrades(trades, new(ValuationMeasure.PresentValue,
            ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = surfaceBindings });
        var prepared = RiskEngine.PrepareConnected(basis.Connected, basis.PricingBindings, [portfolio], basis);

        var relBump = new ConnectedVolatilityBump(anchorRef.SurfaceRevisionId, VolSurfaceShockDefault.Relative, D("0.02"), ConnectedVolatilityBump.RelativeConvention);
        var run = RiskEngine.CalculateExact(prepared, [], [relBump], RiskEngine.ExactNumericalPolicy, CancellationToken.None, RiskDetail.Holdings);
        var pos0 = run.Groups.Single().VolatilityFactors.Single().Positions.Single(p => p.TradeId == trade0.Id);

        var b0 = surfaceBindings[options[0].Id];
        SignedRatio.TryParse(b0.Calibration.AnchorVolatility!.Value.ToString(), out var sigma);
        var upVol = LatticeDecimal.Parse((sigma * new SignedRatio(102, 100)).Format(30, MidpointRounding.ToEven));
        var downVol = LatticeDecimal.Parse((sigma * new SignedRatio(98, 100)).Format(30, MidpointRounding.ToEven));
        ExactMoney Direct(LatticeDecimal v) =>
            ExactMoney.FromMoney(new Money(EuropeanFuturesOptionModel.UnitPrice(options[0].Series.Terms, b0.BaseFutures, v,
                b0.DiscountToExpiry, Market.At, Black76).ToExact(), options[0].Currency)).Scale(options[0].Series.Multiplier).Scale(D("3"));
        var expected = Direct(upVol).Subtract(Direct(downVol)).Scale(D("0.01")).DivideBy(D("2")).DivideBy(D("0.02"));
        Equal(expected.ToExactString(), pos0.Values.Sensitivity.Value.ToExactString(), "European Black-76 exact relativeVega");
    }

    private static void D408SingleAxisDualMeasures()
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var options = Market.Options.Select(o => market.Option(o.Contract)).ToArray();
        var requests = options.Select(o => FuturesOptionPricing.Requests(model, o.Series, FuturesOptionPricing.DailySettlement)).ToArray();
        var built = model.Build(source, [.. requests.SelectMany(r => new[] { r.Underlying, r.Settlement }).Distinct()]);
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var nextDay = new ClockChange(Market.At.AddDays(1), ClockChange.FrozenInputs);

        // Run 1: absolute default 0.01
        var bindingsAbs = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, built, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None));
        var solvedAbs = options.Where(o => bindingsAbs[o.Id].Calibration.AnchorVolatility is not null).ToArray();
        var portfolioAbs = ValuationPortfolio.FromTrades(FuturesOptionSensitivities.UnitHoldings(solvedAbs),
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = bindingsAbs });
        var preparedAbs = RiskEngine.PrepareConnected(built.Connected, built.PricingBindings, [portfolioAbs], built);
        var beforeAbs = bindingsAbs.Values.Sum(b => b.TreePrices);
        var absSelection = new OptionSensitivitySelection(new PnlFactorBump(1, 2),
            new(D("0.000001"), D("0.15")), new(D("0.000001"), D("0.1")), D("0.01"))
        { VolatilityBumpBasis = VolSurfaceShockDefault.Absolute };
        var absResults = FuturesOptionSensitivities.Calculate(preparedAbs, bindingsAbs, absSelection, nextDay, CancellationToken.None)
            .ToDictionary(r => r.InstrumentId);
        var treesAbs = bindingsAbs.Values.Sum(b => b.TreePrices) - beforeAbs;

        // 1 base + (1+6) price + (1+6) vol + (1+1) theta = 17 tree solves per solved series (single axis, NOT 24!)
        Equal((solvedAbs.Length * 17).ToString(), treesAbs.ToString(), "absolute single-axis tree count");

        // Intrinsic fallback (contract 13) reports RelativeVega = Absent(AtIntrinsic).
        var intrinsic = absResults[market.Option(13).Id];
        if (intrinsic.RelativeVega is null || intrinsic.RelativeVega.Value is not null || intrinsic.RelativeVega.Missing != FuturesOptionSensitivities.AtIntrinsic)
            throw new Exception($"Expected intrinsic option RelativeVega to be missing AtIntrinsic; got {intrinsic.RelativeVega}.");

        // Check Call (contract 11): relativeVega ≈ sigma * vega to rounding tolerance.
        var callOpt = market.Option(11);
        var callAbs = absResults[callOpt.Id];
        var iv = bindingsAbs[callOpt.Id].Calibration.AnchorVolatility!.Value;
        var absVega = LatticeDecimal.From(callAbs.Vega.Value ?? throw new Exception("Expected absolute vega."));
        var absRelVega = LatticeDecimal.From(callAbs.RelativeVega?.Value ?? throw new Exception("Expected derived relativeVega."));
        Within(absRelVega, absVega * iv, L("0.000000000001"), "absolute-derived relativeVega = sigma * vega");

        // Run 2: relative default 0.05
        var bindingsRel = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, built, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None));
        var solvedRel = options.Where(o => bindingsRel[o.Id].Calibration.AnchorVolatility is not null).ToArray();
        var portfolioRel = ValuationPortfolio.FromTrades(FuturesOptionSensitivities.UnitHoldings(solvedRel),
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = bindingsRel });
        var preparedRel = RiskEngine.PrepareConnected(built.Connected, built.PricingBindings, [portfolioRel], built);
        var beforeRel = bindingsRel.Values.Sum(b => b.TreePrices);
        var relSelection = new OptionSensitivitySelection(new PnlFactorBump(1, 2),
            new(D("0.000001"), D("0.15")), new(D("0.000001"), D("0.1")), D("0.05"))
        { VolatilityBumpBasis = VolSurfaceShockDefault.Relative };
        var relResults = FuturesOptionSensitivities.Calculate(preparedRel, bindingsRel, relSelection, nextDay, CancellationToken.None)
            .ToDictionary(r => r.InstrumentId);
        var treesRel = bindingsRel.Values.Sum(b => b.TreePrices) - beforeRel;

        Equal((solvedRel.Length * 17).ToString(), treesRel.ToString(), "relative single-axis tree count");

        var callRel = relResults[callOpt.Id];
        var relVega = LatticeDecimal.From(callRel.RelativeVega?.Value ?? throw new Exception("Expected relativeVega."));
        var derivedVega = LatticeDecimal.From(callRel.Vega.Value ?? throw new Exception("Expected derived vega."));
        // Direct central relative difference on CRR tree: (Tree(1.05*iv) - Tree(0.95*iv)) * 0.01 / (2 * 0.05) = (Up - Down) / 10
        SignedRatio.TryParse(iv.ToString(), out var ivRatio);
        var upVol = LatticeDecimal.Parse((ivRatio * new SignedRatio(105, 100)).Format(30, MidpointRounding.ToEven));
        var downVol = LatticeDecimal.Parse((ivRatio * new SignedRatio(95, 100)).Format(30, MidpointRounding.ToEven));
        var f = L(Market.Futures);
        var directRelVega = (AmericanFuturesOptionModel.UnitPrice(callOpt.Series.Terms, f, upVol, L("1"), Market.At, Crr, CancellationToken.None)
            - AmericanFuturesOptionModel.UnitPrice(callOpt.Series.Terms, f, downVol, L("1"), Market.At, Crr, CancellationToken.None)) / L("10");
        Within(relVega, directRelVega, L("0.000000000001"), "direct relativeVega");
        Within(derivedVega, relVega / iv, L("0.000000000001"), "relative-derived vega = relativeVega / sigma");
        // Both bases agree closely on vega and relativeVega!
        Within(derivedVega, absVega, absVega * L("0.005"), "absolute and relative bases agree on vega");
        Within(relVega, absRelVega, absRelVega * L("0.005"), "absolute and relative bases agree on relativeVega");
    }

    private sealed class ExactDecimalConverter : System.Text.Json.Serialization.JsonConverter<ExactDecimal>
    {
        public override ExactDecimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            ExactDecimal.Parse(reader.GetString()!);
        public override void Write(Utf8JsonWriter writer, ExactDecimal value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    private static void BackwardCompatibleSurfaceJson()
    {
        var strict = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            RespectRequiredConstructorParameters = true,
            Converters = { new ExactDecimalConverter() },
        };
        var legacySensJson = """
            {"policy":"option_sensitivities_layers_v1","ticks":1,"priceSteps":2,"absoluteTolerance":"0.000001",
             "deltaRelativeTolerance":"0.15","gammaRelativeTolerance":"0.1","volatilityBump":"0.01",
             "clockSource":"close_convention","clockZone":"America/New_York","dayTo":"2026-06-02T18:30:00Z"}
            """;
        var sens = JsonSerializer.Deserialize<SurfaceSensitivities>(legacySensJson, strict)
            ?? throw new Exception("Legacy SurfaceSensitivities failed to deserialize.");
        if (sens.VolatilityBumpBasis is not null)
            throw new Exception($"Expected null VolatilityBumpBasis on legacy JSON; got {sens.VolatilityBumpBasis}.");

        var legacySeriesJson = """
            {"instrumentId":"11111111-1111-1111-1111-111111111111","value":"0.08","priceBump":"0.1",
             "delta":{"value":"0.5","missing":null},"gamma":{"value":"0.1","missing":null},
             "vega":{"value":"0.003","missing":null},"theta":{"value":"-0.001","missing":null}}
            """;
        var series = JsonSerializer.Deserialize<OptionSeriesSensitivities>(legacySeriesJson, strict)
            ?? throw new Exception("Legacy OptionSeriesSensitivities failed to deserialize.");
        if (series.RelativeVega is not null)
            throw new Exception($"Expected null RelativeVega on legacy JSON; got {series.RelativeVega}.");
    }

    private static (Market Market, MarketSnapshot Source, CurveModel Model, FuturesOptionInstrument[] Options,
        ImmutableDictionary<Guid, FuturesOptionMarketBinding> SurfaceBindings, VolSurfaceAnchorRef AnchorRef,
        PreparedConnectedPortfolioRisk Prepared, Guid CallTradeId, Guid IntrinsicTradeId, Guid Book1Id, Guid? FutureTradeId)
        PrepareBoundAmericanPortfolio(bool includeUnaffectedFuture = false)
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var options = new[] { market.Option(11), market.Option(12), market.Option(13), market.Option(14) };
        var requests = options.SelectMany(o =>
        {
            var (u, s) = FuturesOptionPricing.Requests(model, o.Series, FuturesOptionPricing.DailySettlement);
            return new[] { u, s };
        }).Distinct().ToImmutableArray();
        var basis = model.Build(source, requests);
        var heldBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None));
        var boundSurface = BuildBoundSurface(options, heldBindings, basis, source, Crr, out var anchorRef);
        var surfaceBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.PrepareFromSurface(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None));

        var callTrade = Market.Holding(1, 1, options[0], "2");
        var putTrade = Market.Holding(2, 1, options[1], "1");
        var intrinsicTrade = Market.Holding(3, 1, options[2], "3"); // at intrinsic
        var shortTrade = Market.Holding(4, 2, options[3], "-1");
        var optionPortfolio = ValuationPortfolio.FromTrades([callTrade, putTrade, intrinsicTrade, shortTrade],
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = surfaceBindings });

        var portfolios = new List<ValuationPortfolio> { optionPortfolio };
        Guid? futureTradeId = null;
        if (includeUnaffectedFuture)
        {
            var underlyingReq = FuturesOptionPricing.Requests(model, options[0].Series, FuturesOptionPricing.DailySettlement).Underlying;
            var futureBinding = model.BindFutures(Guid.NewGuid(), underlyingReq, market.Underlying.SettlementMethod, FuturesMarketBinding.Implementation);
            var futureInst = futureBinding.Instrument;
            futureTradeId = Guid.NewGuid();
            var futureTrade = new Trade(futureTradeId.Value, callTrade.BookId,
                [new TradeInstrument(Guid.NewGuid(), futureInst, new Quantity(futureBinding.Series.ContractSize, futureInst.UnitQuantity.Specification),
                    new FuturesExecution(futureBinding, new UnitPrice(D("3"), futureBinding.Quote), Market.At, FuturesSettlementState.Unprocessed))]);
            var (_, futurePortfolio) = FuturesRisk.PreparePortfolio([futureTrade], source, model, FuturesRisk.Implementation, CancellationToken.None);
            portfolios.Add(futurePortfolio);
        }
        var prepared = RiskEngine.PrepareConnected(basis.Connected, basis.PricingBindings, [.. portfolios], basis);
        return (market, source, model, options, surfaceBindings, anchorRef, prepared, callTrade.Id, intrinsicTrade.Id, callTrade.BookId, futureTradeId);
    }

    private static BoundVolSurface BuildBoundSurface(FuturesOptionInstrument[] options, ImmutableDictionary<Guid, FuturesOptionMarketBinding> heldBindings,
        CurveBuild basis, MarketSnapshot source, OptionNumericalPolicy policy, out VolSurfaceAnchorRef anchorRef)
    {
        var builtValues = basis.Values.ToDictionary(v => v.Request);
        var obsIds = options.SelectMany(o =>
        {
            var b = heldBindings[o.Id];
            return builtValues[b.Underlying].Lineage.Select(x => x.Id).Concat(builtValues[b.Settlement].Lineage.Select(x => x.Id));
        }).ToImmutableHashSet();

        var expiries = options.GroupBy(o => (o.Series.Terms.ExpiryAt, o.Series.UnderlyingSeries.Code)).Select(g =>
        {
            var b = heldBindings[g.First().Id];
            return new SurfaceExpiryInput(g.Key.ExpiryAt, g.Key.Code, b.BaseFutures) { DiscountToExpiry = b.DiscountToExpiry };
        }).ToImmutableArray();

        var series = options.Select(o =>
        {
            var b = heldBindings[o.Id];
            var (outcome, vol) = b.Calibration switch
            {
                SolvedVolatility s => (FuturesOptionPricing.SolvedMode, (LatticeDecimal?)s.Volatility),
                IntrinsicFallback => ("at_intrinsic", null),
                _ => throw new Exception("Unexpected calibration."),
            };
            return new SurfaceSeries(o.Series.Key.Code, o.Series.Terms.Right, o.Series.Terms.Strike, o.Series.Terms.ExpiryAt,
                o.Series.UnderlyingSeries.Code, b.BaseSettlement.ToExact(), outcome, vol);
        }).ToImmutableArray();

        var result = VolSurfaces.Build(Model, expiries, series, D("0.25")) with
        {
            PlotInputs = new SurfacePlotInputs("USD/MMBtu", policy.Id, "log_moneyness", "exact"),
        };
        anchorRef = new VolSurfaceAnchorRef(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid());
        return new BoundVolSurface(anchorRef, options[0].Series.Product.Code, Model.Id, policy.Id, source.ValuationAt, result, obsIds, false);
    }

    private static ExactDecimal D(string value) => ExactDecimal.Parse(value);
    private static LatticeDecimal L(string value) => LatticeDecimal.Parse(value);
    private static LatticeDecimal Abs(LatticeDecimal value) => LatticeDecimal.Max(value, L("0") - value);
    private static void Within(LatticeDecimal actual, LatticeDecimal expected, LatticeDecimal tolerance, string label)
    {
        if (Abs(actual - expected).CompareTo(tolerance) > 0)
            throw new Exception($"{label}: expected {expected} within {tolerance}; got {actual}.");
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
