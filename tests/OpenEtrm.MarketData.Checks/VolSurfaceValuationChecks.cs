using System.Collections.Immutable;
using System.Text.Json;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Market = FuturesOptionChecks.OptionMarket;

// Increment 2 (D508 / D510): surface-backed option valuation (vol_surface_bound_v1).
// Verifies bit-for-bit PV and sticky-strike Greeks parity with option_implied_volatility_held_v1
// across American (CRR) and European (Black-76) books, gap-expiry anchors, intrinsic fallbacks,
// anchor receipts without bisection iteration claims, solver-policy parity, staleness refusals,
// and physical/cash lifecycle refusal.
internal static class VolSurfaceValuationChecks
{
    private static readonly OptionNumericalPolicy Crr = OptionNumericalPolicies.Require(OptionNumericalPolicies.CoxRossRubinstein);
    private static readonly OptionNumericalPolicy LeisenReimer = OptionNumericalPolicies.Require(OptionNumericalPolicies.LeisenReimer);
    private static readonly OptionNumericalPolicy Black76 = OptionNumericalPolicies.Require(OptionNumericalPolicies.Black76);
    private static readonly IVolModel Model = VolModels.Require(VolModels.QuadraticLogMoneyness);

    internal static void Run()
    {
        Check("American CRR book under vol_surface_bound_v1 matches option_implied_volatility_held_v1 bit-for-bit on base PV and sticky-strike shocks", AmericanParityAndReceipts);
        Check("European Black-76 book under vol_surface_bound_v1 matches option_implied_volatility_held_v1 bit-for-bit", EuropeanParity);
        Check("gap expiry anchors still price from stored volatilities under sticky strike", GapExpiryAnchors);
        Check("at_intrinsic surface series honors fallback policy and matches IntrinsicFallback bit-for-bit", IntrinsicFallbackParity);
        Check("solver policy mismatch (including Leisen-Reimer against CRR surface) is refused vol_surface_solver_policy", SolverPolicyRefusal);
        Check("stale surface (inputsRevised, valuation instant, pin drift, futures or settlement drift) is refused vol_surface_stale", StalenessRefusals);
        Check("physical and cash option value bindings refuse surface-backed option calibration", LifecycleBindingsRefuseSurface);
        Console.WriteLine("Vol surface valuation checks passed.");
    }

    private static void AmericanParityAndReceipts()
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

        // Baseline: option_implied_volatility_held_v1
        var heldBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None));

        // Build a VolSurfaceResult from those exact solved volatilities and settlements (mirroring VolSurfaceFit).
        var boundSurface = BuildBoundSurface(options, heldBindings, basis, source, Crr, out var anchorRef);

        var surfaceBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.PrepareFromSurface(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None));

        // Verify receipts: solved anchors carry Surface ref and NO bisection iterations/upperBound/residual;
        // intrinsic fallback carries Surface ref and fallback mode.
        foreach (var option in options)
        {
            var held = heldBindings[option.Id].Receipt;
            var surf = surfaceBindings[option.Id].Receipt;
            Equal(FuturesOptionPricing.SurfaceBoundScenarioPolicy, surf.ScenarioPolicy, "scenario policy");
            Equal(held.Mode, surf.Mode, "mode");
            Equal(held.Volatility ?? "", surf.Volatility ?? "", "volatility");
            if (surf.Surface != anchorRef)
                throw new Exception($"Expected anchor receipt Surface {anchorRef}, got {surf.Surface}.");
            if (surf.Mode == FuturesOptionPricing.SolvedMode)
            {
                if (surf.Iterations is not null || surf.UpperBound is not null || surf.Residual is not null)
                    throw new Exception($"Surface anchor receipt must not claim bisection iterations, upperBound or residual: {surf}");
                if (surfaceBindings[option.Id].Calibration is not SurfaceAnchorVolatility)
                    throw new Exception("Solved surface anchor must use SurfaceAnchorVolatility calibration.");
            }
            else if (surf.Residual != held.Residual || surf.Intrinsic != held.Intrinsic)
            {
                throw new Exception($"Intrinsic fallback receipt mismatch: expected {held}, got {surf}.");
            }
        }

        // Compare full risk runs (base PV, up, down, delta, gamma) bit-for-bit across long and short trades.
        ImmutableArray<Trade> trades =
        [
            Market.Holding(1, 1, options[0], "2"),
            Market.Holding(2, 1, options[1], "1"),
            Market.Holding(3, 1, options[2], "3"),
            Market.Holding(4, 1, options[3], "1"),
            Market.Holding(5, 2, options[0], "-1"),
            Market.Holding(6, 2, options[1], "-1"),
        ];
        var bumps = ImmutableArray.Create(market.FuturesBump, market.SettlementBump(11));
        var heldRun = Calculate(model, source, trades, heldBindings, bumps);
        var surfRun = Calculate(model, source, trades, surfaceBindings, bumps);

        AssertRunsBitForBitEqual(heldRun, surfRun);

        // Existing held receipt JSON must still omit Surface cleanly (null).
        var heldJson = JsonSerializer.Serialize(heldBindings[options[0].Id].Receipt);
        if (heldJson.Contains("Surface", StringComparison.OrdinalIgnoreCase))
            throw new Exception($"option_implied_volatility_held_v1 receipt must not emit Surface property: {heldJson}");
        var surfJson = JsonSerializer.Serialize(surfaceBindings[options[0].Id].Receipt);
        if (!surfJson.Contains(anchorRef.SurfaceRevisionId.ToString(), StringComparison.OrdinalIgnoreCase))
            throw new Exception($"vol_surface_bound_v1 receipt must serialize SurfaceRevisionId: {surfJson}");
    }

    private static void EuropeanParity()
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("0.999"), DiscountFactorSource.Explicit);
        var options = new[] { market.EuropeanOption(11), market.EuropeanOption(12), market.EuropeanOption(13), market.EuropeanOption(14) };
        var requests = options.SelectMany(o =>
        {
            var (u, s) = FuturesOptionPricing.Requests(model, o.Series, FuturesOptionPricing.DailySettlement);
            return new[] { u, s };
        }).Distinct().ToImmutableArray();
        var basis = model.Build(source, requests);

        var heldBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.Prepare(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, CancellationToken.None));
        var boundSurface = BuildBoundSurface(options, heldBindings, basis, source, Black76, out _);
        var surfaceBindings = options.ToImmutableDictionary(o => o.Id,
            o => FuturesOptionPricing.PrepareFromSurface(o, basis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, boundSurface, CancellationToken.None));

        ImmutableArray<Trade> trades =
        [
            Market.Holding(1, 1, options[0], "4"),
            Market.Holding(2, 1, options[1], "-2"),
            Market.Holding(3, 2, options[2], "5"),
            Market.Holding(4, 2, options[3], "-2"),
        ];
        var bumps = ImmutableArray.Create(market.FuturesBump);
        AssertRunsBitForBitEqual(Calculate(model, source, trades, heldBindings, bumps), Calculate(model, source, trades, surfaceBindings, bumps));

        // Contract 15 settles at discounted intrinsic (0.999) for European Black-76.
        var fallbackOption = market.EuropeanOption(15);
        var (fu, fs) = FuturesOptionPricing.Requests(model, fallbackOption.Series, FuturesOptionPricing.DailySettlement);
        var fBasis = model.Build(source, [fu, fs]);
        var fHeld = FuturesOptionPricing.Prepare(fallbackOption, fBasis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, CancellationToken.None);
        var fSurface = BuildBoundSurface([fallbackOption], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(fallbackOption.Id, fHeld), fBasis, source, Black76, out _);
        var fSurfBinding = FuturesOptionPricing.PrepareFromSurface(fallbackOption, fBasis, source, discount, FuturesOptionPricing.DailySettlement, Black76, true, fSurface, CancellationToken.None);
        AssertRunsBitForBitEqual(
            Calculate(model, source, [Market.Holding(5, 2, fallbackOption, "-2")], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(fallbackOption.Id, fHeld), bumps),
            Calculate(model, source, [Market.Holding(5, 2, fallbackOption, "-2")], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(fallbackOption.Id, fSurfBinding), bumps));
    }

    private static void GapExpiryAnchors()
    {
        // Only 1 strike (< 5 required by quadratic smile fit) -> expiry status is vol_fit_insufficient_strikes (gap expiry).
        // Under sticky strike, its solved anchor must still price from its stored MarketVolatility bit-for-bit.
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var option = market.Option(11);
        var (u, s) = FuturesOptionPricing.Requests(model, option.Series, FuturesOptionPricing.DailySettlement);
        var basis = model.Build(source, [u, s]);
        var held = FuturesOptionPricing.Prepare(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        var boundSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), basis, source, Crr, out _);

        if (boundSurface.Result.Expiries.Single().Status != "vol_fit_insufficient_strikes")
            throw new Exception($"Expected gap expiry status 'vol_fit_insufficient_strikes', got '{boundSurface.Result.Expiries.Single().Status}'.");

        var fromSurface = FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None);
        Equal(((SolvedVolatility)held.Calibration).Volatility.ToString(), fromSurface.Calibration.AnchorVolatility?.ToString() ?? "", "gap expiry anchor vol");

        ImmutableArray<Trade> trades = [Market.Holding(1, 1, option, "3")];
        var heldRun = Calculate(model, source, trades, ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), [market.FuturesBump]);
        var surfRun = Calculate(model, source, trades, ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, fromSurface), [market.FuturesBump]);

        AssertRunsBitForBitEqual(heldRun, surfRun);
    }

    private static void IntrinsicFallbackParity()
    {
        // Option 14 in Market settles at intrinsic (deep ITM / zero time value -> IntrinsicFallback).
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var option = market.Option(14);
        var (u, s) = FuturesOptionPricing.Requests(model, option.Series, FuturesOptionPricing.DailySettlement);
        var basis = model.Build(source, [u, s]);
        var held = FuturesOptionPricing.Prepare(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        if (held.Calibration is not IntrinsicFallback)
            throw new Exception($"Expected option 14 to be IntrinsicFallback, got {held.Calibration}.");
        var boundSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), basis, source, Crr, out var anchorRef);

        Refused("option_calibration_fallback_undeclared", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, false, boundSurface, CancellationToken.None));

        var surf = FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None);
        if (surf.Calibration is not IntrinsicFallback || surf.Receipt.Surface != anchorRef || surf.Receipt.ScenarioPolicy != FuturesOptionPricing.SurfaceBoundScenarioPolicy)
            throw new Exception($"Unexpected surface intrinsic fallback binding: {surf.Receipt}");

        ImmutableArray<Trade> trades = [Market.Holding(1, 1, option, "2")];
        var heldRun = Calculate(model, source, trades, ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), [market.FuturesBump]);
        var surfRun = Calculate(model, source, trades, ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, surf), [market.FuturesBump]);
        AssertRunsBitForBitEqual(heldRun, surfRun);
    }

    private static ExactGroupedRiskRun Calculate(CurveModel model, MarketSnapshot source, ImmutableArray<Trade> trades,
        ImmutableDictionary<Guid, FuturesOptionMarketBinding> bindings, ImmutableArray<QuoteBump> bumps)
    {
        var portfolio = ValuationPortfolio.FromTrades(trades,
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = bindings });
        var prepared = RiskEngine.Prepare(model, source, [portfolio]);
        return RiskEngine.CalculateExact(prepared, bumps, RiskEngine.ExactNumericalPolicy, detail: RiskDetail.Holdings);
    }

    private static void SolverPolicyRefusal()
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var option = market.Option(11);
        var (u, s) = FuturesOptionPricing.Requests(model, option.Series, FuturesOptionPricing.DailySettlement);
        var basis = model.Build(source, [u, s]);
        var held = FuturesOptionPricing.Prepare(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        var boundSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), basis, source, Crr, out _);

        // Leisen-Reimer valuation against a CRR-fitted surface MUST refuse vol_surface_solver_policy.
        Refused("vol_surface_solver_policy", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, LeisenReimer, true, boundSurface, CancellationToken.None));

        // PlotInputs policy drift on stored surface also refuses vol_surface_solver_policy.
        var tamperedPlot = boundSurface with
        {
            Result = boundSurface.Result with { PlotInputs = boundSurface.Result.PlotInputs! with { OptionPolicy = LeisenReimer.Id } }
        };
        Refused("vol_surface_solver_policy", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, tamperedPlot, CancellationToken.None));
    }

    private static void StalenessRefusals()
    {
        var market = new Market();
        var source = market.Snapshot();
        var model = market.Model();
        var option = market.Option(11);
        var discountObsId = Guid.NewGuid();
        var discount = new ObservedDiscounting(D("0.99"), discountObsId, source.ValuationAt, option.Series.Currency);
        var (u, s) = FuturesOptionPricing.Requests(model, option.Series, FuturesOptionPricing.DailySettlement);
        var basis = model.Build(source, [u, s]);
        var held = FuturesOptionPricing.Prepare(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        var boundSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, held), basis, source, Crr, out _,
            extraInputObservationIds: [discountObsId]);

        // Sanity: fresh surface passes.
        _ = FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None);

        // 1. inputsRevised == true -> vol_surface_stale.
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true,
                boundSurface with { InputsRevised = true }, CancellationToken.None));

        // 2. ValuationAt differs -> vol_surface_stale.
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true,
                boundSurface with { ValuationAt = source.ValuationAt.AddMinutes(-1) }, CancellationToken.None));

        // 3. Missing discount observation in surface inputs -> vol_surface_stale.
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true,
                boundSurface with { InputObservationIds = boundSurface.InputObservationIds.Remove(discountObsId) }, CancellationToken.None));

        // 4. Missing underlying or settlement observation in surface inputs -> vol_surface_stale.
        var underlyingObsId = basis.Values.Single(v => v.Request == u).Lineage.First().Id;
        var settlementObsId = basis.Values.Single(v => v.Request == s).Lineage.First().Id;
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true,
                boundSurface with { InputObservationIds = boundSurface.InputObservationIds.Remove(underlyingObsId) }, CancellationToken.None));
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true,
                boundSurface with { InputObservationIds = boundSurface.InputObservationIds.Remove(settlementObsId) }, CancellationToken.None));

        // 5. Stored futures or settlement value differs from valuation base build -> vol_surface_stale.
        var driftedFutures = boundSurface with
        {
            Result = boundSurface.Result with
            {
                Expiries = [boundSurface.Result.Expiries[0] with { Futures = boundSurface.Result.Expiries[0].Futures!.Value + LatticeDecimal.Parse("0.01") }]
            }
        };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, driftedFutures, CancellationToken.None));

        var driftedSettlement = boundSurface with
        {
            Result = boundSurface.Result with
            {
                Series = [boundSurface.Result.Series[0] with { Series = boundSurface.Result.Series[0].Series with { Settlement = boundSurface.Result.Series[0].Series.Settlement!.Value + D("0.001") } }]
            }
        };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, driftedSettlement, CancellationToken.None));

        // 6. Held series absent from stored surface -> vol_surface_stale.
        var missingSeries = boundSurface with { Result = boundSurface.Result with { Series = [] } };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, missingSeries, CancellationToken.None));

        // 7. Discount factor drift without new pillar observations (e.g. currency default switched to undiscounted or explicit df) -> vol_surface_stale (H2).
        var undiscounted = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, undiscounted, FuturesOptionPricing.DailySettlement, Crr, true, boundSurface, CancellationToken.None));
        var missingDiscount = boundSurface with
        {
            Result = boundSurface.Result with { Expiries = [boundSurface.Result.Expiries[0] with { DiscountToExpiry = null }] }
        };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, missingDiscount, CancellationToken.None));

        // 8. Malformed stored surface with duplicate expiry or series raises vol_surface_stale instead of InvalidOperationException (L3).
        var duplicateExpiry = boundSurface with
        {
            Result = boundSurface.Result with { Expiries = [boundSurface.Result.Expiries[0], boundSurface.Result.Expiries[0]] }
        };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, duplicateExpiry, CancellationToken.None));
        var duplicateSeries = boundSurface with
        {
            Result = boundSurface.Result with { Series = [boundSurface.Result.Series[0], boundSurface.Result.Series[0]] }
        };
        Refused("vol_surface_stale", () =>
            FuturesOptionPricing.PrepareFromSurface(option, basis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, duplicateSeries, CancellationToken.None));
    }

    private static void LifecycleBindingsRefuseSurface()
    {
        var market = new Market();
        var cashUnderlying = market.Underlying with { SettlementMethod = "cash" };
        var cashModel = market.Model(underlying: cashUnderlying);
        var source = market.Snapshot().WithKnowledge(Guid.NewGuid(), Market.At);
        var at = source.ValuationAt;
        var discount = new ExplicitDiscounting(D("1"), DiscountFactorSource.Undiscounted);
        var option = market.Option(11);
        var u = market.UnderlyingRequest;
        var s = market.SettlementRequest(11);
        var cashBasis = cashModel.Build(source, [u, s]);
        var heldCash = FuturesOptionPricing.Prepare(option, cashBasis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        var cashSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, heldCash), cashBasis, source, Crr, out _);
        var cashSurfaceBinding = FuturesOptionPricing.PrepareFromSurface(option, cashBasis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, cashSurface, CancellationToken.None);

        var trade = Market.Holding(91, 1, option, "1");
        var key = new MeasureBinding(trade.Id, trade.Instruments.Single().Id);
        var rule = new FuturesOptionAutomaticRule(market.R(option.Series.AutomaticExerciseRule), 1, "settlement_moneyness_v1", D("0"), "abandon", "abandon");
        var futureBinding = cashModel.BindFutures(Guid.NewGuid(), u, "cash", FuturesMarketBinding.Implementation);
        var margin = new FuturesMarginPolicy(Guid.NewGuid(), 1, u.Contract, u.Curve, at.AddDays(-1), cashUnderlying.LastTradingAt.AddDays(1),
            [new(Guid.NewGuid(), at.AddDays(1), at.AddDays(3), FuturesMarginPhase.Daily),
             new(Guid.NewGuid(), cashUnderlying.LastTradingAt, cashUnderlying.LastTradingAt.AddDays(2), FuturesMarginPhase.Final)],
            new(option.Currency, D("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal), FuturesMargin.HeldBindingRounding,
            FuturesMarginOpening.AfterOpeningInstant, FuturesMarginPolicy.Version);
        var cashPolicy = new CashFuturesOptionPolicy(CashFuturesOptionPolicy.Version, CashFuturesOptionPolicy.ReferenceStopping,
            CashFuturesOptionPolicy.ReferenceCalibration, CashFuturesOptionPolicy.IntrinsicStrategy, FuturesMarginValueBinding.FlatReference);
        var cashBinding = new FuturesOptionCashValueBinding(cashPolicy, rule, PhysicalOptionTerminal.Automatic, margin,
            new ExplicitDiscounting(D("0.95"), DiscountFactorSource.Explicit), futureBinding);

        var cashPortfolio = ValuationPortfolio.FromTrades([trade],
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
            {
                OptionBindings = ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, cashSurfaceBinding),
                CashOptionValueBindings = ImmutableDictionary<MeasureBinding, FuturesOptionCashValueBinding>.Empty.Add(key, cashBinding)
            });
        Refused("option_policy", () => cashPortfolio.Declare(source));

        var physModel = market.Model();
        var physBasis = physModel.Build(source, [u, s]);
        var heldPhys = FuturesOptionPricing.Prepare(option, physBasis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, CancellationToken.None);
        var physSurface = BuildBoundSurface([option], ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, heldPhys), physBasis, source, Crr, out _);
        var physSurfaceBinding = FuturesOptionPricing.PrepareFromSurface(option, physBasis, source, discount, FuturesOptionPricing.DailySettlement, Crr, true, physSurface, CancellationToken.None);

        var asset = new CapturedPriceSource(u, physBasis.Connected, physBasis.PricingBindings[u]);
        var from = new DateTimeOffset(2041, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var gas = new OpenEtrm.MarketData.Gas.GasPhysicalDeliveryTerms(Guid.NewGuid(), market.Underlying.Key, market.Underlying.LotQuantity, option.Currency,
            market.R("hub"), from, from.AddDays(1), from.AddDays(2), u, OpenEtrm.MarketData.Gas.GasHoldingCarrying.Nominal,
            OpenEtrm.MarketData.Gas.GasPhysicalDeliveryTerms.Version);
        var finalMargin = new FuturesMarginOccurrence(Guid.NewGuid(), market.Underlying.LastTradingAt, market.Underlying.LastTradingAt.AddDays(1), FuturesMarginPhase.Final);
        var deliveryMargin = new FuturesMarginPolicy(Guid.NewGuid(), 1, u.Contract, u.Curve, at.AddDays(-1), finalMargin.At.AddDays(1), [finalMargin],
            new(option.Currency, D("0.01"), CashTieRule.ToEven, CashRoundingStage.PaymentTotal), FuturesMargin.HeldBindingRounding,
            FuturesMarginOpening.AfterOpeningInstant, FuturesMarginPolicy.DeliveryVersion) { Delivery = new(Guid.NewGuid(), 1, gas) };
        var physPolicy = new PhysicalOptionPolicy(PhysicalOptionPolicy.Version, PhysicalOptionPolicy.FrozenBasis, PhysicalOptionPolicy.ReferenceStopping,
            PhysicalOptionPolicy.ReferenceCalibration, PhysicalOptionPolicy.IntrinsicStrategy);
        var physicalBinding = new FuturesOptionPhysicalValueBinding(physPolicy, rule, PhysicalOptionTerminal.Automatic, deliveryMargin, asset, null,
            new ExplicitDiscounting(D("0.9"), DiscountFactorSource.Explicit), FuturesPhysicalBasisValueBinding.SameDeliverable,
            physModel.BindFutures(Guid.NewGuid(), u, "physical", FuturesMarketBinding.Implementation));

        var physicalPortfolio = ValuationPortfolio.FromTrades([trade],
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null)
            {
                OptionBindings = ImmutableDictionary<Guid, FuturesOptionMarketBinding>.Empty.Add(option.Id, physSurfaceBinding),
                PhysicalOptionValueBindings = ImmutableDictionary<MeasureBinding, FuturesOptionPhysicalValueBinding>.Empty.Add(key, physicalBinding)
            });
        Refused("option_policy", () => physicalPortfolio.Declare(source));
    }

    private static BoundVolSurface BuildBoundSurface(FuturesOptionInstrument[] options,
        ImmutableDictionary<Guid, FuturesOptionMarketBinding> bindings, CurveBuild basis, MarketSnapshot snapshot,
        OptionNumericalPolicy policy, out VolSurfaceAnchorRef anchorRef, IEnumerable<Guid>? extraInputObservationIds = null)
    {
        var values = basis.Values.ToDictionary(v => v.Request);
        var surfaceSeries = options.Select(o =>
        {
            var b = bindings[o.Id];
            var (outcome, vol) = b.Calibration switch
            {
                SolvedVolatility solved => (FuturesOptionPricing.SolvedMode, (LatticeDecimal?)solved.Volatility),
                IntrinsicFallback => ("at_intrinsic", null),
                _ => throw new InvalidOperationException(),
            };
            return new SurfaceSeries(o.Series.Key.Code, o.Series.Terms.Right, o.Series.Terms.Strike, o.Series.Terms.ExpiryAt,
                o.Series.UnderlyingSeries.Code, values[b.Settlement].Price.Value, outcome, vol);
        }).ToImmutableArray();

        var expiries = options.GroupBy(o => (o.Series.Terms.ExpiryAt, o.Series.UnderlyingSeries.Code)).Select(g =>
        {
            var b = bindings[g.First().Id];
            return new SurfaceExpiryInput(g.Key.ExpiryAt, g.Key.Code, LatticeDecimal.From(values[b.Underlying].Price.Value))
            {
                DiscountToExpiry = b.DiscountToExpiry
            };
        }).ToImmutableArray();

        var built = VolSurfaces.Build(Model, expiries, surfaceSeries, D("0.25")) with
        {
            PlotInputs = new("USD/MMBtu", policy.Id, SurfaceAxes.NumericalPolicy, NormalDistribution.ImplementationId)
        };
        var inputIds = basis.Values.SelectMany(v => v.Lineage).Select(o => o.Id)
            .Concat(extraInputObservationIds ?? [])
            .ToImmutableHashSet();
        anchorRef = new VolSurfaceAnchorRef(Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid());
        return new BoundVolSurface(anchorRef, options[0].Series.Product.Code, Model.Id, policy.Id, snapshot.ValuationAt,
            built, inputIds, InputsRevised: false);
    }

    private static void AssertRunsBitForBitEqual(ExactGroupedRiskRun expected, ExactGroupedRiskRun actual)
    {
        static string Project(ExactGroupedRiskRun run) => JsonSerializer.Serialize(new
        {
            groups = run.Groups.Select(g => new
            {
                baseValues = g.BaseValues.OrderBy(v => v.BookId).ThenBy(v => v.Currency.Code).Select(v => v.Value.ToExactString()),
                basePositions = g.BasePositions.OrderBy(p => p.TradeId).ThenBy(p => p.BindingId).Select(p => new { p.TradeId, p.BindingId, val = p.Value.ToExactString() }),
                factors = g.Factors.Select(f => new
                {
                    series = f.Bump.Input.Series.Id,
                    size = f.Bump.Size.ToString(),
                    positions = f.Positions.OrderBy(p => p.TradeId).ThenBy(p => p.BindingId).Select(p => new
                    {
                        trade = p.TradeId,
                        book = p.BookId,
                        binding = p.BindingId,
                        values = new[] { p.Values.Base.ToExactString(), p.Values.Up.ToExactString(), p.Values.Down.ToExactString(), p.Values.Delta.Value.ToExactString(), p.Values.Gamma.Value.ToExactString() },
                    }),
                    totals = f.Totals.OrderBy(t => t.BookId).ThenBy(t => t.Values.Base.Currency.Code).Select(t => new[]
                    {
                        t.Values.Base.ToExactString(), t.Values.Up.ToExactString(), t.Values.Down.ToExactString(), t.Values.Delta.Value.ToExactString(), t.Values.Gamma.Value.ToExactString()
                    }),
                }),
            }),
        });
        Equal(Project(expected), Project(actual), "risk run parity");
    }

    private sealed class ObservedDiscounting(ExactDecimal factor, Guid observationId, DateTimeOffset at, ReferenceKey currency) : ISideDiscounting
    {
        public ImmutableArray<SidePaymentFactor> Resolve(ImmutableArray<SidePaymentKey> payments, MarketSnapshot snapshot)
        {
            var refDate = DateOnly.FromDateTime(at.UtcDateTime);
            var obs = new MarketObservation(new ObservationKey(snapshot.Definitions.CatalogId, observationId),
                new SeriesKey(snapshot.Definitions, Guid.NewGuid()), new ReferenceKey(currency.Revision, "rate_src"),
                ObservationRole.Parameter, PublicationState.Final, at, D("0.04"));
            var conv = RateConventionSet.Parse("actual_365_fixed", "continuous", "linear_zero", "none", "decimal_per_year");
            return [.. payments.Select(p => new SidePaymentFactor(p, factor, snapshot, DiscountFactorSource.CurrencyDefault)
            {
                RateDefinition = new RateDiscountDefinition(Guid.NewGuid(), new CurveKey(snapshot.Definitions, "usd_rate"), currency,
                    new ReferenceKey(currency.Revision, "rate_src"), refDate, DateOnly.FromDateTime(p.PaymentAt.UtcDateTime), conv,
                    RateCurveMath.Policy, [new RateDiscountPillar(DateOnly.FromDateTime(p.PaymentAt.UtcDateTime), obs)])
            })];
        }
    }

    private static ExactDecimal D(string text) => ExactDecimal.Parse(text);

    private static void Equal(string expected, string actual, string label)
    {
        if (expected != actual) throw new Exception($"{label}: expected '{expected}', got '{actual}'.");
    }

    private static void Refused(string code, Action action)
    {
        try { action(); }
        catch (MarketDataException error) when (error.Code == code) { return; }
        catch (MarketDataException error) { throw new Exception($"Expected '{code}', got '{error.Code}': {error.Message}"); }
        throw new Exception($"Expected refusal '{code}', but operation succeeded.");
    }

    private static void Check(string name, Action body)
    {
        body();
        Console.WriteLine("PASS " + name);
    }
}
