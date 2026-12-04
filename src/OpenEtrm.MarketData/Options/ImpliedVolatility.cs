using System.Globalization;

namespace OpenEtrm.MarketData.Options;

public abstract record OptionCalibration
{
    /// <summary>Held annualized volatility for pricing models, whether solved directly or read from a stored surface anchor.</summary>
    public LatticeDecimal? AnchorVolatility => this switch
    {
        SolvedVolatility solved => solved.Volatility,
        SurfaceAnchorVolatility anchor => anchor.Volatility,
        _ => null,
    };
}

// Residual = price at Volatility - settlement. UpperBound is the effective top of
// the bracket: the policy's VolatilityMax, or lower where the tree's range ends.
public sealed record SolvedVolatility(LatticeDecimal Volatility, LatticeDecimal Residual, int Iterations, LatticeDecimal UpperBound)
    : OptionCalibration;

// Stored solved volatility read from an exact certified volatility surface revision (D512 Increment 2).
// Does not claim bisection iterations or bracket metadata, which a stored surface does not keep.
public sealed record SurfaceAnchorVolatility(LatticeDecimal Volatility, VolSurfaceAnchorRef Source) : OptionCalibration
{
    public SurfaceSliceTransport? Transport { get; init; }
}

// Intrinsic is the model's value at zero volatility at the base futures price: intrinsic
// for an American series, the discount factor times intrinsic for a European one.
// Residual = settlement - Intrinsic. For an American series it is at most one clearing
// increment below zero; for a European one it also takes up the policy's discount
// tolerance. Scenarios value the option as exercised: max(0, the zero-volatility value
// at the scenario futures price + Residual), so a negative residual never makes a
// negative value.
public sealed record IntrinsicFallback(LatticeDecimal Intrinsic, LatticeDecimal Residual) : OptionCalibration;

// Finds the volatility at which the series' model, the tree or the formula its
// numerical policy names, reproduces an option's settlement price within half its
// clearing increment. Each input maps to one outcome, tested in this order:
//   1. invalid inputs or policy, before any price         -> option_input / option_terms / option_numerical_policy / option_expired
//      (settlement and increment, the model's own input checks, then the bracket and iteration limit);
//   2. settlement < the least the model admits            -> option_settlement_below_intrinsic
//      (FuturesOptionModels.LeastSettlement);
//   3. settlement <= price at VolatilityMin               -> IntrinsicFallback when declared,
//                                                            else option_calibration_fallback_undeclared;
//   4. settlement > price at the effective upper bound    -> option_settlement_above_bound;
//   5. bisection within MaxIterations                     -> SolvedVolatility, else option_calibration_nonconvergent.
// Bisection on volatility is deterministic and needs no derivatives: each midpoint
// is (lo + hi) / 2 rounded half-even at 30 digits, and the first one within half an
// increment is returned.
public static class ImpliedVolatility
{
    public const string FallbackMode = "option_settlement_at_intrinsic_v1";
    public const string DiscountedFallbackMode = "option_settlement_at_discounted_intrinsic_v1";

    // The fallback a valuation policy declares for a series of this style.
    public static string FallbackModeFor(FuturesOptionTerms terms) =>
        terms.ExerciseStyle == FuturesOptionTerms.European ? DiscountedFallbackMode : FallbackMode;
    // Whether a calibration receipt's mode is a fallback of either style, rather than a solved volatility.
    public static bool IsFallback(string? mode) => mode is FallbackMode or DiscountedFallbackMode;

    private static readonly LatticeDecimal Zero = LatticeDecimal.Parse("0");
    private static readonly LatticeDecimal Two = LatticeDecimal.Parse("2");
    // The tree's extreme node stays below 10^23, a decade inside LatticeDecimal's range.
    private static readonly LatticeDecimal LnNodeLimit = LatticeDecimal.Parse("100000000000000000000000").Ln();

    public static OptionCalibration Solve(FuturesOptionTerms terms, LatticeDecimal settlement, LatticeDecimal futures,
        LatticeDecimal discountToExpiry, LatticeDecimal clearingIncrement, DateTimeOffset valuationAt, OptionNumericalPolicy policy,
        bool fallbackDeclared, CancellationToken ct)
    {
        if (settlement.CompareTo(Zero) < 0)
            throw new MarketDataException("option_input", $"The settlement price must not be negative; got {settlement}.");
        if (clearingIncrement.CompareTo(Zero) <= 0)
            throw new MarketDataException("option_input", $"The clearing increment must be positive; got {clearingIncrement}.");
        var years = FuturesOptionModels.ValidateInputs(terms, futures, discountToExpiry, valuationAt, policy);
        if (policy.MaxIterations < 1 || policy.VolatilityMin.CompareTo(Zero) <= 0 || policy.VolatilityMin.CompareTo(policy.VolatilityMax) >= 0)
            throw new MarketDataException("option_numerical_policy",
                $"Policy '{policy.Id}' needs at least one iteration and 0 < VolatilityMin < VolatilityMax.");

        var strike = LatticeDecimal.From(terms.Strike);
        var centred = policy.Lattice == OptionLattice.CentredOnStrike;
        // The formula has no range, so its bracket's top is the policy's.
        var upperBound = policy.Lattice == OptionLattice.ClosedForm ? policy.VolatilityMax
            : centred ? CentredUpperBound(futures, strike, years, policy) : UpperBound(futures, years, policy);
        // A tree centred on the strike reaches as far beyond the strike as the futures price lies from it, so its range
        // depends on both prices.
        if (upperBound.CompareTo(policy.VolatilityMin) <= 0)
            throw new MarketDataException("option_input", centred
                ? $"At futures {futures} and strike {strike} the tree's range admits no volatility above VolatilityMin {policy.VolatilityMin}."
                : $"At futures {futures} the tree's range admits no volatility above VolatilityMin {policy.VolatilityMin}.");

        LatticeDecimal Price(LatticeDecimal volatility) =>
            FuturesOptionModels.UnitPrice(terms, futures, volatility, discountToExpiry, valuationAt, policy, ct);
        var series = $"{terms.Right} strike {terms.Strike} expiring {terms.ExpiryAt:O}";

        var floor = FuturesOptionModels.Floor(terms, futures, discountToExpiry);
        var least = FuturesOptionModels.LeastSettlement(terms, futures, discountToExpiry, clearingIncrement, policy);
        if (settlement.CompareTo(least) < 0)
            throw new MarketDataException("option_settlement_below_intrinsic", policy.DiscountTolerance is { } allowed
                ? $"{series}: settlement {settlement} is below {least}: intrinsic {terms.Intrinsic(futures)} at a discount factor {allowed} under {discountToExpiry}, less one increment ({clearingIncrement})."
                : $"{series}: settlement {settlement} is more than one increment ({clearingIncrement}) below intrinsic {floor}.");

        var low = policy.VolatilityMin;
        if (settlement.CompareTo(Price(low)) <= 0)
            return fallbackDeclared ? new IntrinsicFallback(floor, settlement - floor)
                : throw new MarketDataException("option_calibration_fallback_undeclared",
                    $"{series}: settlement {settlement} is at or below the price at VolatilityMin {low}, and the valuation policy does not declare {FallbackModeFor(terms)}.");

        var high = upperBound;
        var highPrice = Price(high);
        if (settlement.CompareTo(highPrice) > 0)
            throw new MarketDataException("option_settlement_above_bound",
                $"{series}: settlement {settlement} is above {highPrice}, the price at the upper volatility bound {upperBound}.");

        var tolerance = clearingIncrement / Two;
        for (var iteration = 1; iteration <= policy.MaxIterations; iteration++)
        {
            var middle = (low + high) / Two;
            var residual = Price(middle) - settlement;
            if (LatticeDecimal.Max(residual, Zero - residual).CompareTo(tolerance) <= 0)
                return new SolvedVolatility(middle, residual, iteration, upperBound);
            if (residual.CompareTo(Zero) < 0) low = middle; else high = middle;
        }
        throw new MarketDataException("option_calibration_nonconvergent",
            $"{series}: no volatility within {policy.MaxIterations.ToString(CultureInfo.InvariantCulture)} halvings reprices settlement {settlement} within {tolerance}.");
    }

    // The largest volatility whose rebuilt tree keeps F*exp(sigma*sqrt(Steps*T)) and
    // exp(sigma*sqrt(Steps*T)) itself below 10^23:
    // sigma = (ln 10^23 - max(ln F, 0)) / sqrt(Steps*T), capped at VolatilityMax.
    private static LatticeDecimal UpperBound(LatticeDecimal futures, LatticeDecimal years, OptionNumericalPolicy policy)
    {
        var steps = LatticeDecimal.Parse(policy.Steps.ToString(CultureInfo.InvariantCulture));
        var rangeLimit = (LnNodeLimit - LatticeDecimal.Max(futures.Ln(), Zero)) / (steps * years).Sqrt();
        return rangeLimit.CompareTo(policy.VolatilityMax) < 0 ? rangeLimit : policy.VolatilityMax;
    }

    // A tree centred on the strike has no closed form for the volatility at which the largest number it forms, its
    // highest node or its widest spread, reaches 10^23. That number rises with the volatility, so the bracket is halved
    // MaxIterations times and the largest volatility found to keep it below 10^23 is the bound. VolatilityMin itself
    // out of range leaves no volatility to solve for.
    private static LatticeDecimal CentredUpperBound(LatticeDecimal futures, LatticeDecimal strike, LatticeDecimal years, OptionNumericalPolicy policy)
    {
        bool Fits(LatticeDecimal volatility) => StrikeCentredLattice.LogRange(futures, strike, volatility, years, policy.Steps).CompareTo(LnNodeLimit) <= 0;
        if (Fits(policy.VolatilityMax)) return policy.VolatilityMax;
        var (low, high) = (policy.VolatilityMin, policy.VolatilityMax);
        if (!Fits(low)) return low;
        for (var halving = 0; halving < policy.MaxIterations; halving++)
        {
            var middle = (low + high) / Two;
            if (Fits(middle)) low = middle; else high = middle;
        }
        return low;
    }
}
