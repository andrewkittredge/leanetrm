using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Options;

/// <summary>
/// Scenario-owned smooth smile-transport metadata attached to a surface-backed anchor volatility input (D512 Increment 3 / D522).
/// Kept invisible to instruments (Principle 1): pricers read only PricingInputs.Volatility while ConnectedScenario performs transport.
/// </summary>
public sealed record SurfaceSliceTransport(
    CurveRequest Underlying,
    LatticeDecimal BaseFutures,
    ExactDecimal Strike,
    string ModelId,
    string ExpiryStatus,
    SmileParameters? Parameters,
    LatticeDecimal? MinFittedLogMoneyness,
    LatticeDecimal? MaxFittedLogMoneyness,
    string? WingRule);

/// <summary>
/// Smooth sticky-moneyness smile transport and fixed-strike / fixed-moneyness P&amp;L volatility movement helpers (D512 Increment 3 / D522).
/// </summary>
public static class VolSurfaceTransport
{
    private static readonly LatticeDecimal Zero = LatticeDecimal.Parse("0");

    /// <summary>
    /// Validates that a volatility input can participate in sticky_moneyness_model_v1.
    /// Refuses missing surface provenance, missing definition wing rule, and unfitted/gap expiries even at base PV.
    /// </summary>
    public static SurfaceSliceTransport RequireStickyMoneyness(SurfaceSliceTransport? transport)
    {
        if (transport is null)
            throw new MarketDataException("vol_dynamics_policy",
                "Sticky-moneyness volatility dynamics requires surface-backed option valuation (vol_surface_bound_v1).");
        if (transport.WingRule is null)
            throw new MarketDataException("vol_dynamics_wing_rule_missing",
                "The bound volatility surface definition does not declare a transport wing rule; configure model_continuation_v1 or refuse before using sticky_moneyness_model_v1.");
        if (transport.WingRule is not (VolTransportWingRules.ModelContinuation or VolTransportWingRules.Refuse))
            throw new MarketDataException("vol_dynamics_wing_rule_missing",
                $"Unsupported transport wing rule '{transport.WingRule}' on bound volatility surface definition.");
        if (transport.ExpiryStatus != "fitted" || transport.Parameters is null ||
            transport.MinFittedLogMoneyness is null || transport.MaxFittedLogMoneyness is null ||
            transport.MinFittedLogMoneyness.Value.CompareTo(transport.MaxFittedLogMoneyness.Value) > 0)
            throw new MarketDataException("vol_dynamics_unfitted",
                $"The bound volatility surface expiry is not fitted ('{transport.ExpiryStatus}'); sticky_moneyness_model_v1 does not fall back to sticky strike.");
        if (transport.BaseFutures.CompareTo(Zero) <= 0 || transport.Strike.CompareTo(default) <= 0)
            throw new MarketDataException("scenario_volatility",
                "Sticky-moneyness smile transport requires positive base futures and option strike prices.");
        _ = VolModels.Require(transport.ModelId);
        return transport;
    }

    /// <summary>
    /// Computes the smooth smile transport increment delta_hat = sigma_hat(k') - sigma_hat(k) for a scenario futures price F'.
    /// Returns 0 when F' == F_0 (after validating the slice is fitted and has a wing rule).
    /// </summary>
    public static LatticeDecimal SmileSlide(SurfaceSliceTransport transport, LatticeDecimal scenarioFutures)
    {
        var valid = RequireStickyMoneyness(transport);
        if (scenarioFutures.CompareTo(Zero) <= 0)
            throw new MarketDataException("scenario_volatility",
                "Sticky-moneyness smile transport requires a positive scenario underlying futures price.");
        if (scenarioFutures == valid.BaseFutures) return Zero;

        var model = VolModels.Require(valid.ModelId);
        var strike = LatticeDecimal.From(valid.Strike);
        var kBase = (strike / valid.BaseFutures).Ln();
        var kShocked = (strike / scenarioFutures).Ln();
        var kMin = valid.MinFittedLogMoneyness!.Value;
        var kMax = valid.MaxFittedLogMoneyness!.Value;
        var outOfRange = kBase.CompareTo(kMin) < 0 || kBase.CompareTo(kMax) > 0
            || kShocked.CompareTo(kMin) < 0 || kShocked.CompareTo(kMax) > 0;
        if (outOfRange && valid.WingRule == VolTransportWingRules.Refuse)
            throw new MarketDataException("vol_dynamics_wing_refused",
                "The shocked log-moneyness moved outside the expiry's fitted strike range under the definition's refuse transport wing rule.");

        var hatBase = model.Evaluate(valid.Parameters!, kBase);
        var hatShocked = model.Evaluate(valid.Parameters!, kShocked);
        if (hatBase.CompareTo(Zero) <= 0 || hatShocked.CompareTo(Zero) <= 0)
            throw new MarketDataException("vol_dynamics_nonpositive",
                "Smooth model continuation evaluated to a non-positive volatility at the transported moneyness.");
        return hatShocked - hatBase;
    }

    /// <summary>
    /// Computes the transported anchor volatility sigma_base + sigma_hat(k') - sigma_hat(k) in exact rational arithmetic.
    /// </summary>
    public static SignedRatio TransportVolatility(VolatilityInput input, LatticeDecimal scenarioFutures)
    {
        ArgumentNullException.ThrowIfNull(input);
        var transport = RequireStickyMoneyness(input.Transport);
        var slide = SmileSlide(transport, scenarioFutures);
        if (slide == Zero) return input.Ratio;
        if (!SignedRatio.TryParse(slide.ToString(), out var slideRatio))
            throw new MarketDataException("scenario_volatility", "Unable to represent the transported smile increment as an exact rational.");
        var transported = input.Ratio + slideRatio;
        if (transported.Numerator.Sign <= 0)
            throw new MarketDataException("vol_dynamics_nonpositive",
                "Sticky-moneyness smile transport produced a non-positive volatility at the shocked futures price.");
        return transported;
    }

    /// <summary>
    /// Computes a continuing option series' exact volatility movement for P&amp;L attribution under the selected volatility dynamics.
    /// Under sticky_strike_v1: sigma_close - sigma_open (fixed strike).
    /// Under sticky_moneyness_model_v1: sigma_close - (sigma_open + sigma_hat_open(k_close) - sigma_hat_open(k_open)) (fixed moneyness).
    /// </summary>
    public static PnlVolatilityMovement VolatilityMovement(
        string axis,
        VolatilityInput opening,
        LatticeDecimal? closingVolatility,
        LatticeDecimal? closingFutures,
        string dynamics)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var selected = VolSurfaceDynamics.Require(dynamics);
        if (string.IsNullOrWhiteSpace(axis))
            throw new MarketDataException("pnl_factor_movement", "Supply an explicit volatility sensitivity axis identity.");

        if (selected == VolSurfaceDynamics.StickyMoneynessModel)
            _ = RequireStickyMoneyness(opening.Transport);

        if (closingVolatility is not { } sigmaClose)
            return new(axis, opening.Id, selected, opening.Value, null, null, null, TradingPnlAttribution.ClosingVolatilityUnavailable);

        if (!SignedRatio.TryParse(sigmaClose.ToString(), out var closeRatio) || closeRatio.Numerator.Sign <= 0)
            throw new MarketDataException("volatility_input", "Closing anchor volatility must be a positive exact decimal.");

        if (selected == VolSurfaceDynamics.StickyStrike)
        {
            var change = closeRatio - opening.Ratio;
            return new(axis, opening.Id, selected, opening.Value, sigmaClose.ToString(), "0", FormatExactDelta(change), null);
        }

        if (closingFutures is not { } fClose)
            return new(axis, opening.Id, selected, opening.Value, sigmaClose.ToString(), null, null, TradingPnlAttribution.ClosingPriceUnavailable);

        var transport = RequireStickyMoneyness(opening.Transport);
        var slide = SmileSlide(transport, fClose);
        if (!SignedRatio.TryParse(slide.ToString(), out var slideRatio))
            throw new MarketDataException("scenario_volatility", "Unable to represent the opening smile slide as an exact rational.");
        var transported = opening.Ratio + slideRatio;
        if (transported.Numerator.Sign <= 0)
            throw new MarketDataException("vol_dynamics_nonpositive",
                "Sticky-moneyness smile transport produced a non-positive opening transported volatility at the closing futures price.");
        var effective = closeRatio - transported;
        return new(axis, opening.Id, selected, opening.Value, sigmaClose.ToString(), slide.ToString(), FormatExactDelta(effective), null);
    }

    private static string FormatExactDelta(SignedRatio value) =>
        value.Numerator.IsZero ? "0" : value.Format(30, MidpointRounding.ToEven);
}
