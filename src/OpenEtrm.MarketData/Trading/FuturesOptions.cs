using System.Collections.Immutable;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData.Options;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Risk;

namespace OpenEtrm.MarketData.Trading;

// A listed option on an exact futures series, American or European as its series
// states, valued per option contract. As for FuturesContract, the exact series key
// is the economic identity; the observation role, calibration and discounting
// belong to the pricing binding.
[EconomicDefinition("FuturesOptionInstrument_v1")]
public sealed partial record FuturesOptionInstrument : Instrument
{
    public const string PremiumPaidUpFront = "premium_paid_up_front";
    public override bool SupportsQuantityScaling => true;
    [IdentityField]
    public ReferenceKey SeriesKey => Series.Key;
    public FuturesOptionSeriesSpecification Series { get; }
    public override ReferenceKey Currency => Series.Currency;
    public override Quantity UnitQuantity => new(ExactDecimal.Parse("1"), Series.LotQuantity);

    public FuturesOptionInstrument(FuturesOptionSeriesSpecification series)
        : base(ContractIdentity.FuturesOption(series?.Key ?? default))
    {
        if (series is null || series.Terms is null || series.Multiplier.CompareTo(default) <= 0 ||
            series.ClearingIncrement.CompareTo(default) <= 0 || series.Terms.Strike.CompareTo(default) <= 0 ||
            !TradingInstant.IsSupported(series.Terms.ExpiryAt) ||
            series.LastTradingAt is { } lastTrade && (!TradingInstant.IsSupported(lastTrade) || lastTrade > series.Terms.ExpiryAt) ||
            series.InstructionCutoffAt is { } cutoff && (!TradingInstant.IsSupported(cutoff) || cutoff > series.Terms.ExpiryAt) ||
            series.ContraryInstructionsAllowed && series.InstructionCutoffAt is null ||
            string.IsNullOrWhiteSpace(series.AutomaticExerciseRule) ||
            new[] { series.Product, series.UnderlyingSeries, series.Currency, series.LotQuantity }.Any(k =>
                k.Revision != series.Key.Revision || string.IsNullOrWhiteSpace(k.Code)))
            throw Error("option_definition", "An exact option series needs positive strike, multiplier and increment, " +
                "a supported expiry, any stated cutoff before it (required where contrary instructions are accepted), an exercise rule " +
                "and references in its own revision.");
        if (series.PremiumStyle != PremiumPaidUpFront)
            throw Error("unsupported", $"Premium style '{series.PremiumStyle}' is not supported; only {PremiumPaidUpFront} is bookable.");
        Series = series;
    }

    internal override void RequireSameDefinition(Instrument other)
    {
        base.RequireSameDefinition(other);
        if (other is not FuturesOptionInstrument option || option.Series != Series)
            throw Error("instrument_identity", "An exact option series key cannot reinterpret its immutable terms.");
    }

    // Holdings are signed whole option contracts.
    public override void ValidateBinding(Quantity quantity, DeliveryCoverage? coverage)
    {
        base.ValidateBinding(quantity, coverage);
        if (quantity.Specification != Series.LotQuantity || quantity.Amount == default || !quantity.Amount.IsMultipleOf(ExactDecimal.Parse("1")))
            throw Error("option_lots", "Supply a nonzero signed whole number of option contracts.");
    }

    public override UnitPricingContract Declare(UnitValuationContext context)
    {
        var binding = Binding(context);
        if(context.PhysicalOptionValue() is {} physical)return DeclarePhysical(context,binding,physical);
        if(context.CashOptionValue() is {} cash)return DeclareCash(context,binding,cash);
        var heldVolatility = binding.Calibration.AnchorVolatility;
        return new(Id, binding.Policy.Id, [binding.Underlying], UnitQuantity.Specification, Currency) { Time = heldVolatility is not null?
            ValuationTimeDependency.Between(context.CalculationAt,IntervalEnd(context.CalculationAt)):ValuationTimeDependency.Pinned,
            DiscountInputs=[new(new(Id,0,Series.Terms.ExpiryAt,Currency){Timing=ValueTimingKind.Instant},binding.Discounting)],
            Volatility=ReferenceVolatility(binding,heldVolatility),
            // The tree's value repeats its pattern once per price step of the underlying. A tree centred on the strike has
            // none at a unit discount, the formula has none, and an option valued at intrinsic has no model.
            PriceSteps=PriceSteps(binding,heldVolatility,binding.DiscountToExpiry,context.CalculationAt) };
    }
    private ImmutableArray<VolatilityInput> ReferenceVolatility(FuturesOptionMarketBinding binding,LatticeDecimal? volatility)=>
        volatility is {} sigma
            ?[new(binding.Id,sigma.ToString(),VolatilityInput.Annualized)
            {
                SurfaceId=binding.Surface?.SurfaceRevisionId??VolSurfaceDefinitions.ProductTargetId(Series.Product),
                Transport=binding.Calibration is SurfaceAnchorVolatility anchor?anchor.Transport:null
            }]
            :[];
    // Where the event-free interval of a solved valuation ends. An American holder's rights change at a stated
    // instruction cutoff, so the interval ends at one still ahead. A European series is exercised only at expiry.
    private DateTimeOffset IntervalEnd(DateTimeOffset at)=>Series.Terms.ExerciseStyle==FuturesOptionTerms.American&&
        Series.InstructionCutoffAt is {} cutoff&&cutoff>at?cutoff:Series.Terms.ExpiryAt;
    public override ImmutableArray<DeclaredPriceStep> ResolvePriceSteps(UnitValuationContext context,UnitPricingContract declaration)
    {
        if(context.PhysicalOptionValue() is not null||context.CashOptionValue() is not null)return [];
        var binding=Binding(context);
        if(binding.Calibration.AnchorVolatility is null)return [];
        var volatility=ScenarioVolatility(context.Inputs,binding.Id);
        return PriceSteps(binding,volatility,LatticeDecimal.From(Discount(context,binding).DiscountFactor),context.CalculationAt);
    }
    private static LatticeDecimal ScenarioVolatility(PricingInputs inputs,Guid bindingId)
    {
        var volatility=LatticeDecimal.Parse(inputs.Volatility(bindingId).Format(30,MidpointRounding.ToEven));
        if(volatility.CompareTo(default)<=0)
            throw Error("scenario_volatility","The shifted volatility rounded to zero or below at the option solver scale.");
        return volatility;
    }
    private static ImmutableArray<DeclaredPriceStep> PriceSteps(FuturesOptionMarketBinding binding,LatticeDecimal? volatility,LatticeDecimal factor,DateTimeOffset at)=>
        volatility is {} sigma&&FuturesOptionModels.PriceStep(binding.Instrument.Series.Terms,binding.BaseFutures,sigma,
            factor,at,binding.Policy) is {} step&&step.ToExact() is var exact&&exact.CompareTo(default)>0?[new(binding.Underlying,exact)]:[];

    // The unit price at the scenario futures price is rounded once, half-even, to
    // the 18-digit working scale before the multiplier is applied.
    public override UnitValuation PV(UnitValuationContext context)
    {
        if (context.Measure != ValuationMeasure.PresentValue)
            throw new MarketDataException("valuation_measure", "Futures options implement present value only.");
        var binding = Binding(context);
        if(context.PhysicalOptionValue() is {} physical)return PhysicalValue(context,binding,physical);
        if(context.CashOptionValue() is {} cash)return CashValue(context,binding,cash);
        var inputs = context.Inputs;
        if (inputs.SnapshotId != binding.SnapshotId)
            throw Error("option_context", $"Option series {Series.Key.Code} was calibrated on another snapshot.");
        context.Market!.Model.RequireFuturesOptionDefinition(Series, binding.Underlying, binding.Settlement);
        var futures = LatticeDecimal.From(inputs.ExactPrice(binding.Underlying).ToUnitPriceExact().Value);
        var discount=Discount(context,binding);
        var volatility=binding.Calibration.AnchorVolatility is not null?ScenarioVolatility(inputs,binding.Id):(LatticeDecimal?)null;
        var unit = binding.UnitPrice(futures, inputs.ValuationAt, context.Cancellation,LatticeDecimal.From(discount.DiscountFactor),volatility).ToExact();
        return new(context, ExactMoney.FromMoney(new Money(unit, Currency)).Scale(Series.Multiplier), UnitQuantity.Specification);
    }
    private SidePaymentKey MarginPayment(FuturesMarginOccurrence occurrence)=>new(occurrence.Id,0,occurrence.DueAt,Currency){Timing=ValueTimingKind.Instant};
    private ImmutableArray<PhysicalOptionMarginDiscount> MarginFactors(UnitValuationContext context,ImmutableArray<FuturesMarginOccurrence> margins)
    {
        var factors=context.Inputs.Discounts([..margins.Where(o=>o.DueAt>context.CalculationAt).Select(MarginPayment)]).ToDictionary(f=>f.Payment);
        return [..margins.Select(o=>new PhysicalOptionMarginDiscount(o.Id,o.DueAt,o.DueAt<=context.CalculationAt?LatticeDecimal.Parse("1"):
            LatticeDecimal.From(factors[MarginPayment(o)].DiscountFactor)))];
    }
    private SidePaymentFactor Discount(UnitValuationContext context,FuturesOptionMarketBinding binding)
    {
        var discount=context.Inputs.Discounts([new(Id,0,Series.Terms.ExpiryAt,Currency){Timing=ValueTimingKind.Instant}]).Single();
        // Binding already verifies the original provider factor against the
        // calibration. Lifecycle redeclaration consumes separately verified
        // exact-instant evidence at its event clock, without a generic roll.
        var exactLifecycle=context.IsLifecycleProjection&&context.CalculationAt>context.Snapshot.ValuationAt&&discount.ClockRoll is null&&
            discount.Source==DiscountFactorSource.CurrencyDefault&&discount.RateDefinition is{CurveTerms:not null,Timing:{} timing}&&
            timing.Implementation==RateDiscountTiming.Version&&timing.CalculationAt==context.CalculationAt&&timing.PaymentAt==Series.Terms.ExpiryAt;
        if(!exactLifecycle&&LatticeDecimal.From(discount.ClockRoll?.SourceFactor??discount.DiscountFactor)!=binding.DiscountToExpiry)
            throw Error("option_context","The discount provider must retain the calibration's exact source factor.");
        return discount;
    }

    private FuturesOptionMarketBinding Binding(UnitValuationContext context)
    {
        var binding = context.FuturesOption(Id);
        var payment=new SidePaymentKey(Id,0,Series.Terms.ExpiryAt,Currency){Timing=ValueTimingKind.Instant};
        var factors=binding.Discounting?.Resolve([payment],context.Snapshot)??throw Error("option_context","The calibration requires its exact source discount provider.");
        if(factors.IsDefault||factors.Length!=1||factors[0].Payment!=payment||!factors[0].Snapshot.HasSameInputs(context.Snapshot)||
            LatticeDecimal.From(factors[0].DiscountFactor)!=binding.DiscountToExpiry)
            throw Error("option_context","The source expiry factor must match the retained volatility calibration.");
        if (binding.Instrument.Series != Series)
            throw Error("valuation_binding", "The selected binding must retain the exact option terms.");
        return binding;
    }

    internal static MarketDataException Error(string code, string message) => new(code, message);
}

// Calibration results from one pinned base snapshot. Scenarios reprice at the held
// calibration and the scenario futures price; they never re-solve.
// SnapshotId is the pinned base snapshot the calibration came from.
public sealed record FuturesOptionMarketBinding(Guid Id, FuturesOptionInstrument Instrument, CurveRequest Underlying,
    CurveRequest Settlement, string ObservationRole, OptionCalibration Calibration, LatticeDecimal BaseFutures,
    LatticeDecimal BaseSettlement, LatticeDecimal DiscountToExpiry, OptionNumericalPolicy Policy, Guid SnapshotId)
{
    public required ISideDiscounting Discounting {get;init;}
    public string ScenarioPolicy { get; init; } = FuturesOptionPricing.ScenarioPolicy;
    public VolSurfaceAnchorRef? Surface { get; init; }
    public Guid Id { get; } = Id != Guid.Empty ? Id : throw FuturesOptionInstrument.Error("valuation_binding", "A binding needs an exact identity.");
    public FuturesOptionInstrument Instrument { get; } = Instrument ?? throw FuturesOptionInstrument.Error("valuation_binding", "A binding needs its option.");
    public string ObservationRole { get; } = ObservationRole == FuturesOptionPricing.DailySettlement ? ObservationRole
        : throw FuturesOptionInstrument.Error("option_observation_role", $"Observation role '{ObservationRole}' is not supported.");
    public OptionCalibration Calibration { get; } = Calibration ?? throw FuturesOptionInstrument.Error("valuation_binding", "A binding needs its calibration.");
    public OptionNumericalPolicy Policy { get; } = Policy ?? throw FuturesOptionInstrument.Error("valuation_binding", "A binding needs its numerical policy.");
    public Guid SnapshotId { get; } = SnapshotId != Guid.Empty ? SnapshotId
        : throw FuturesOptionInstrument.Error("valuation_binding", "A binding needs its calibration snapshot.");

    // Solved: the series' model, the tree or the formula, at the held volatility.
    // Fallback: treated as exercised, so the model's zero-volatility value at the
    // scenario price, intrinsic for an American series and the scenario's discount
    // times intrinsic for a European one, plus the base residual, floored at zero.
    public LatticeDecimal UnitPrice(LatticeDecimal futures, DateTimeOffset valuationAt, CancellationToken ct,LatticeDecimal discount,LatticeDecimal? volatility)
    {
        switch (Calibration)
        {
            case SolvedVolatility:
            case SurfaceAnchorVolatility:
                if (Policy.Lattice != OptionLattice.ClosedForm) RecordTreePrice();
                return FuturesOptionModels.UnitPrice(Instrument.Series.Terms, futures, volatility??throw FuturesOptionInstrument.Error("risk_dependency","Solved option pricing requires its declared volatility input."), discount, valuationAt, Policy, ct);
            case IntrinsicFallback fallback:
                return LatticeDecimal.Max(FuturesOptionModels.Floor(Instrument.Series.Terms, futures, discount) + fallback.Residual, LatticeDecimal.Parse("0"));
            default:
                throw FuturesOptionInstrument.Error("valuation_binding", "Unsupported calibration mode.");
        }
    }

    // Work only: how many tree prices this binding's valuations have evaluated since it was prepared. The formula has no tree.
    public int TreePrices => Volatile.Read(ref trees.Count);
    internal void RecordTreePrice()=>Interlocked.Increment(ref trees.Count);
    private readonly TreeCount trees = new();
    private sealed class TreeCount { public int Count; }

    public FuturesOptionCalibrationReceipt Receipt => Calibration switch
    {
        SolvedVolatility s => Record(FuturesOptionPricing.SolvedMode, s.Volatility.ToString(), s.Residual.ToString(), s.Iterations, s.UpperBound.ToString(), null, null),
        SurfaceAnchorVolatility a => Record(FuturesOptionPricing.SolvedMode, a.Volatility.ToString(), null, null, null, null, a.Source),
        IntrinsicFallback f => Record(ImpliedVolatility.FallbackModeFor(Instrument.Series.Terms), null, f.Residual.ToString(), null, null, f.Intrinsic.ToString(), Surface),
        _ => throw FuturesOptionInstrument.Error("valuation_binding", "Unsupported calibration mode."),
    };

    private FuturesOptionCalibrationReceipt Record(string mode, string? volatility, string? residual, int? iterations,
        string? upperBound, string? intrinsic, VolSurfaceAnchorRef? surface) =>
        new(Instrument.Id, Instrument.SeriesKey, Policy.Id, ScenarioPolicy, BaseFutures.ToString(), BaseSettlement.ToString(),
            DiscountToExpiry.ToString(), mode, volatility, residual, iterations, upperBound, intrinsic) { Surface = surface };
}

// What a run records per option series: its calibration inputs and policies, the
// mode, and the solved volatility or the fallback's zero-volatility value at the base
// price (intrinsic, discounted for a European series), with lattice values as exact
// decimal strings. Surface-backed anchors record Surface and leave bisection fields null.
public sealed record FuturesOptionCalibrationReceipt(Guid InstrumentId, ReferenceKey Series, string NumericalPolicy, string ScenarioPolicy,
    string BaseFutures, string Settlement, string DiscountToExpiry, string Mode,
    string? Volatility, string? Residual, int? Iterations, string? UpperBound, string? Intrinsic)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public VolSurfaceAnchorRef? Surface { get; init; }
}

public static class FuturesOptionPricing
{
    public const string ScenarioPolicy = "option_implied_volatility_held_v1";
    public const string SurfaceBoundScenarioPolicy = "vol_surface_bound_v1";
    public const string SolvedMode = "solved";
    public const string DailySettlement = "daily_settlement";

    // Calibrates one option from the base build: the option's and its underlying's
    // prices under the same observation role, and the discount to expiry.
    public static FuturesOptionMarketBinding Prepare(FuturesOptionInstrument option, CurveBuild basis, MarketSnapshot snapshot,
        ISideDiscounting discounting, string observationRole, OptionNumericalPolicy policy, bool fallbackDeclared, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (option is null || basis is null || snapshot is null || discounting is null || policy is null)
            throw FuturesOptionInstrument.Error("option_context", "Supply the option, its base build, snapshot, discounting and numerical policy.");
        if (!basis.Snapshot.HasSameInputs(snapshot) || !basis.Scenario.IsBase)
            throw FuturesOptionInstrument.Error("option_context", "Calibrate from the unshocked base build of this exact snapshot.");
        var role = Role(observationRole);
        var series = option.Series;
        var label = $"Option series {series.Key.Code}";
        RequireLive(series, snapshot, label);
        var model = basis.Model;
        var built = basis.Values.ToDictionary(v => v.Request);
        var (underlying, settlement) = Requests(model, built.Keys, series, role, label);
        model.RequireFuturesOptionDefinition(series, underlying, settlement);
        var discount = LatticeDecimal.From(DiscountFactorToExpiry(option, discounting, snapshot, label).DiscountFactor);
        var futures = LatticeDecimal.From(built[underlying].Price.Value);
        var optionPrice = LatticeDecimal.From(built[settlement].Price.Value);
        OptionCalibration calibration;
        try
        {
            FuturesOptionModels.RequireStyle(series.Terms, policy);
            calibration = ImpliedVolatility.Solve(series.Terms, optionPrice, futures, discount,
                LatticeDecimal.From(series.ClearingIncrement), snapshot.ValuationAt, policy, fallbackDeclared, ct);
        }
        catch (MarketDataException error) { throw new MarketDataException(error.Code, $"{label}: {error.Message}", error); }
        var id = ContractIdentity.FromCanonical($"futures_option_binding_v1:{option.Id:D}:{snapshot.Id:D}:{underlying.Curve.Code}:{underlying.Contract.Id:D}:" +
            $"{settlement.Curve.Code}:{settlement.Contract.Id:D}:{observationRole}:{policy.Id}:{fallbackDeclared}:{discount}");
        return new(id, option, underlying, settlement, observationRole, calibration, futures, optionPrice, discount, policy, snapshot.Id){Discounting=discounting};
    }

    // Prepares one option from its product's bound stored volatility surface revision (D512 Increment 2).
    // Validates solver-policy parity, input freshness (inputsRevised, valuation instant, pinned settlements and
    // discount pillar observations, exact futures/settlement values) and reads anchor volatilities without re-solving.
    public static FuturesOptionMarketBinding PrepareFromSurface(FuturesOptionInstrument option, CurveBuild basis, MarketSnapshot snapshot,
        ISideDiscounting discounting, string observationRole, OptionNumericalPolicy policy, bool fallbackDeclared, BoundVolSurface surface, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (option is null || basis is null || snapshot is null || discounting is null || policy is null || surface is null)
            throw FuturesOptionInstrument.Error("option_context", "Supply the option, its base build, snapshot, discounting, numerical policy and bound volatility surface.");
        if (!basis.Snapshot.HasSameInputs(snapshot) || !basis.Scenario.IsBase)
            throw FuturesOptionInstrument.Error("option_context", "Prepare surface-backed options from the unshocked base build of this exact snapshot.");
        var role = Role(observationRole);
        var series = option.Series;
        var label = $"Option series {series.Key.Code}";
        RequireLive(series, snapshot, label);
        var model = basis.Model;
        var built = basis.Values.ToDictionary(v => v.Request);
        var (underlying, settlement) = Requests(model, built.Keys, series, role, label);
        model.RequireFuturesOptionDefinition(series, underlying, settlement);
        var expiryFactor = DiscountFactorToExpiry(option, discounting, snapshot, label);
        var discount = LatticeDecimal.From(expiryFactor.DiscountFactor);
        var futuresValue = built[underlying];
        var settlementValue = built[settlement];
        var futures = LatticeDecimal.From(futuresValue.Price.Value);
        var optionPrice = LatticeDecimal.From(settlementValue.Price.Value);

        try { FuturesOptionModels.RequireStyle(series.Terms, policy); }
        catch (MarketDataException error) { throw new MarketDataException(error.Code, $"{label}: {error.Message}", error); }

        if (surface.SolverPolicy != policy.Id || surface.Result.PlotInputs?.OptionPolicy is { } plotPolicy && plotPolicy != policy.Id)
            throw FuturesOptionInstrument.Error("vol_surface_solver_policy",
                $"{label}: bound surface uses solver policy '{surface.SolverPolicy}', which does not match valuation policy '{policy.Id}'.");

        if (surface.InputsRevised || surface.ValuationAt != snapshot.ValuationAt || surface.ProductCode != series.Product.Code)
            throw FuturesOptionInstrument.Error("vol_surface_stale",
                $"{label}: the bound volatility surface revision is stale for this close or valuation instant.");

        var requiredObs = futuresValue.Lineage.Select(o => o.Id)
            .Concat(settlementValue.Lineage.Select(o => o.Id))
            .Concat(expiryFactor.RateDefinition?.Pillars.Select(p => p.Observation.Key.Id) ?? []);
        if (requiredObs.Any(id => !surface.InputObservationIds.Contains(id)))
            throw FuturesOptionInstrument.Error("vol_surface_stale",
                $"{label}: the bound volatility surface was fitted on different settlement or discount observations than this valuation.");

        var matchingExpiries = surface.Result.Expiries.Where(e =>
            e.ExpiryAt == series.Terms.ExpiryAt && e.UnderlyingCode == series.UnderlyingSeries.Code).Take(2).ToArray();
        if (matchingExpiries.Length != 1 || matchingExpiries[0].Futures is not { } surfaceFutures || surfaceFutures != futures)
            throw FuturesOptionInstrument.Error("vol_surface_stale",
                $"{label}: the bound volatility surface's underlying futures settlement differs from this valuation.");
        var surfaceExpiry = matchingExpiries[0];
        if (surfaceExpiry.DiscountToExpiry is not { } surfaceDiscount || surfaceDiscount != discount)
            throw FuturesOptionInstrument.Error("vol_surface_stale",
                $"{label}: the bound volatility surface's expiry discount factor differs from this valuation.");

        var matchingSeries = surface.Result.Series.Where(s =>
            s.Series.Code == series.Key.Code && s.Series.Right == series.Terms.Right &&
            s.Series.Strike == series.Terms.Strike && s.Series.ExpiryAt == series.Terms.ExpiryAt &&
            s.Series.UnderlyingCode == series.UnderlyingSeries.Code).Take(2).ToArray();
        if (matchingSeries.Length != 1 || matchingSeries[0].Series.Settlement is not { } surfaceSettlement || surfaceSettlement != settlementValue.Price.Value)
            throw FuturesOptionInstrument.Error("vol_surface_stale",
                $"{label}: the bound volatility surface does not contain this series' current settlement.");
        var surfaceEntry = matchingSeries[0];

        OptionCalibration calibration;
        var outcome = surfaceEntry.Series.Outcome;
        if (outcome == SolvedMode)
        {
            if (surfaceEntry.Series.MarketVolatility is not { } vol || vol.CompareTo(LatticeDecimal.Parse("0")) <= 0)
                throw FuturesOptionInstrument.Error("vol_surface_stale",
                    $"{label}: the bound volatility surface records a solved anchor without a positive volatility.");
            LatticeDecimal? minK = null, maxK = null;
            if (surfaceExpiry.Status == "fitted")
            {
                var fitRows = surface.Result.Series
                    .Where(s => s.FitPoint && s.Series.ExpiryAt == surfaceExpiry.ExpiryAt &&
                        s.Series.UnderlyingCode == surfaceExpiry.UnderlyingCode)
                    .ToArray();
                if (fitRows.Length == 0 || fitRows.Any(s => s.LogMoneyness is null))
                    throw FuturesOptionInstrument.Error("vol_surface_stale",
                        $"{label}: the bound volatility surface marks expiry fitted without valid fit-point log-moneyness coordinates.");
                var fitKs = fitRows.Select(s => s.LogMoneyness!.Value).ToArray();
                minK = fitKs.Min();
                maxK = fitKs.Max();
                if (!surfaceExpiry.Grid.IsDefaultOrEmpty)
                {
                    for (var i = 1; i < surfaceExpiry.Grid.Length; i++)
                        if (surfaceExpiry.Grid[i].LogMoneyness.CompareTo(surfaceExpiry.Grid[i - 1].LogMoneyness) < 0)
                            throw FuturesOptionInstrument.Error("vol_surface_stale",
                                $"{label}: the bound volatility surface grid is not monotonically ordered by log-moneyness.");
                    if (surfaceExpiry.Grid[0].LogMoneyness != minK || surfaceExpiry.Grid[^1].LogMoneyness != maxK)
                        throw FuturesOptionInstrument.Error("vol_surface_stale",
                            $"{label}: the bound volatility surface grid bounds do not match its fitted strike range.");
                }
            }
            var transport = new SurfaceSliceTransport(underlying, futures, series.Terms.Strike, surface.ModelId,
                surfaceExpiry.Status, surfaceExpiry.Parameters, minK, maxK, surface.TransportWingRule);
            calibration = new SurfaceAnchorVolatility(vol, surface.Source) { Transport = transport };
        }
        else if (outcome == "at_intrinsic")
        {
            var floor = FuturesOptionModels.Floor(series.Terms, futures, discount);
            var least = FuturesOptionModels.LeastSettlement(series.Terms, futures, discount, LatticeDecimal.From(series.ClearingIncrement), policy);
            if (optionPrice.CompareTo(least) < 0)
                throw FuturesOptionInstrument.Error("option_settlement_below_intrinsic", $"{label}: settlement {optionPrice} is below the model floor {least}.");
            if (!fallbackDeclared)
                throw FuturesOptionInstrument.Error("option_calibration_fallback_undeclared",
                    $"{label}: settlement is at intrinsic on the bound surface and the valuation policy does not declare {ImpliedVolatility.FallbackModeFor(series.Terms)}.");
            calibration = new IntrinsicFallback(floor, optionPrice - floor);
        }
        else
        {
            throw FuturesOptionInstrument.Error(outcome, $"{label}: the bound volatility surface records '{outcome}' for this series.");
        }

        var id = ContractIdentity.FromCanonical($"futures_option_binding_v1:{SurfaceBoundScenarioPolicy}:{surface.Source.SurfaceRevisionId:D}:" +
            $"{option.Id:D}:{snapshot.Id:D}:{underlying.Curve.Code}:{underlying.Contract.Id:D}:" +
            $"{settlement.Curve.Code}:{settlement.Contract.Id:D}:{observationRole}:{policy.Id}:{fallbackDeclared}:{discount}");
        return new(id, option, underlying, settlement, observationRole, calibration, futures, optionPrice, discount, policy, snapshot.Id)
        {
            Discounting = discounting,
            ScenarioPolicy = SurfaceBoundScenarioPolicy,
            Surface = surface.Source,
        };
    }

    // FuturesRisk.Calculate's contract plus the option inputs. Each distinct option
    // series is calibrated once from the unstressed base; stress layers and the
    // base/up/down futures scenarios then reprice at the held calibration.
    public static RiskRun Calculate(ImmutableArray<Trade> trades, MarketSnapshot snapshot, CurveModel model,
        ImmutableArray<QuoteBump> bumps, string implementation, string numericalPolicy, OptionNumericalPolicy policy, bool fallbackDeclared,
        ISideDiscounting discounting, string observationRole, CancellationToken cancellation = default, RiskDetail detail = RiskDetail.Holdings,
        ImmutableArray<QuoteShift> stress = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (implementation != ScenarioPolicy)
            throw new MarketDataException("risk_convention", $"Select the {ScenarioPolicy} scenario policy.");
        if (model is null || snapshot is null)
            throw FuturesOptionInstrument.Error("option_context", "Supply an explicit market model and snapshot.");
        if (trades.IsDefaultOrEmpty || trades.Any(t => t is null))
            throw new MarketDataException("risk_position", "Select explicit live holdings before running risk.");
        Role(observationRole);
        var options = trades.SelectMany(t => t.Instruments).Select(p => p.Instrument as FuturesOptionInstrument ??
            throw new MarketDataException("risk_position", "This operation values futures-option holdings only.")).GroupBy(o => o.Id).Select(g =>
        {
            if (g.Any(o => o.Series != g.First().Series))
                throw FuturesOptionInstrument.Error("instrument_identity", "An exact option series key cannot reinterpret its immutable terms.");
            return g.First();
        }).OrderBy(o => o.Id).ToArray();
        var requests = options.SelectMany(o =>
        {
            RequireLive(o.Series, snapshot, $"Option series {o.Series.Key.Code}");
            var (underlying, settlement) = Requests(model, o.Series, observationRole);
            return new[] { underlying, settlement };
        }).Distinct().ToImmutableArray();
        var basis = model.Build(snapshot, requests, cancellation);
        var bindings = options.ToImmutableDictionary(o => o.Id,
            o => Prepare(o, basis, snapshot, discounting, observationRole, policy, fallbackDeclared, cancellation));
        var portfolio = ValuationPortfolio.FromTrades(trades,
            new(ValuationMeasure.PresentValue, ImmutableDictionary<Guid, FuturesMarketBinding>.Empty, null) { OptionBindings = bindings });
        var result = FuturesRisk.Calculate(basis, portfolio, snapshot, model, bumps, numericalPolicy, cancellation, detail, stress);
        return result with { OptionCalibrations = [.. options.Select(o => bindings[o.Id].Receipt)], ScenarioPolicy = ScenarioPolicy };
    }

    // The two curve requests an option series is calibrated from: its underlying future's and its own settlement, each
    // the one curve in the model observing that contract under the selected role.
    public static (CurveRequest Underlying, CurveRequest Settlement) Requests(CurveModel model, FuturesOptionSeriesSpecification series, string observationRole)
    {
        if (model is null || series is null)
            throw FuturesOptionInstrument.Error("option_context", "Supply an explicit market model and option series.");
        return Requests(model, model.ListedRequests(ContractKind.Future, series.UnderlyingSeries)
            .Concat(model.ListedRequests(ContractKind.FutureOption, series.Key)), series, Role(observationRole), $"Option series {series.Key.Code}");
    }

    private static ObservationRole Role(string observationRole) => observationRole == DailySettlement ? ObservationRole.DailySettlement
        : throw FuturesOptionInstrument.Error("option_observation_role", $"Observation role '{observationRole}' is not supported; release 1 values options at {DailySettlement}.");

    private static void RequireLive(FuturesOptionSeriesSpecification series, MarketSnapshot snapshot, string label)
    {
        if (snapshot.ValuationAt >= series.Terms.ExpiryAt)
            throw FuturesOptionInstrument.Error("option_expired", $"{label}: valuation at {snapshot.ValuationAt:O} is not before expiry at {series.Terms.ExpiryAt:O}.");
    }

    private static (CurveRequest Underlying, CurveRequest Settlement) Requests(CurveModel model, IEnumerable<CurveRequest> available,
        FuturesOptionSeriesSpecification series, ObservationRole role, string label)
    {
        var candidates = available.ToArray();
        return (Select(model, candidates, ContractKind.Future, series.UnderlyingSeries, role, $"{label}: underlying futures", "option_underlying_missing"),
            Select(model, candidates, ContractKind.FutureOption, series.Key, role, $"{label}: settlement", "option_settlement_missing"));
    }

    // The one curve observing the series' contract under the selected role. Another
    // role is never a stand-in.
    private static CurveRequest Select(CurveModel model, CurveRequest[] available, ContractKind kind, ReferenceKey series,
        ObservationRole role, string label, string missingCode)
    {
        var listed = available.Where(r => model.ContractDefinition(r.Contract) is var c && c.Kind == kind && c.FuturesSeries == series).ToArray();
        var matching = listed.Where(r => model.AssetDefinition(r.Curve).DirectRole == role).ToArray();
        return matching.Length switch
        {
            1 => matching[0],
            > 1 => throw FuturesOptionInstrument.Error("valuation_binding", $"{label} is observed by more than one curve under {role}."),
            _ => throw (listed.Length > 0
                ? FuturesOptionInstrument.Error("option_observation_role", $"{label} is not observed under {role}; another role is not a stand-in.")
                : FuturesOptionInstrument.Error(missingCode, $"{label} has no curve in the market.")),
        };
    }

    private static SidePaymentFactor DiscountFactorToExpiry(FuturesOptionInstrument option, ISideDiscounting discounting, MarketSnapshot snapshot, string label)
    {
        var expiry = new SidePaymentKey(option.Id, 0, option.Series.Terms.ExpiryAt, option.Series.Currency){Timing=ValueTimingKind.Instant};
        var factors = discounting.Resolve([expiry], snapshot);
        if (factors.IsDefault || factors.Length != 1 || factors[0] is null || factors[0].Payment != expiry)
            throw FuturesOptionInstrument.Error("option_discount", $"{label}: the selected discounting supplies no factor to expiry.");
        return factors[0];
    }
}
