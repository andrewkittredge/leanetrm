using System.Numerics;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.MarketData.Fx;

// Arithmetic over already selected factors. The bundle owns currency, date and
// source eligibility; this helper neither chooses inputs nor rounds an FX rate.
public static class FxMath
{
    public const string ZeroBasis="fx_zero_basis_covered_interest_parity_v1";
    public static SignedRatio Forward(ExactDecimal spot,ExactDecimal baseSpot,ExactDecimal quoteSpot,
        ExactDecimal baseMaturity,ExactDecimal quoteMaturity,string policy)
    {
        if(policy!=ZeroBasis)throw new MarketDataException("fx_basis_policy","Select the explicit synthetic zero-basis parity policy.");
        if(new[]{spot,baseSpot,quoteSpot,baseMaturity,quoteMaturity}.Any(v=>v.CompareTo(default)<=0))
            throw new MarketDataException("fx_factor","FX spot and currency discount factors must be strictly positive.");
        var value=new SignedRatio(spot.ScaledValue,ExactDecimal.WorkingScale);
        value=FxReportingNumerics.Multiply(value,new(quoteSpot.ScaledValue,baseSpot.ScaledValue));
        return FxReportingNumerics.Multiply(value,new(baseMaturity.ScaledValue,quoteMaturity.ScaledValue));
    }
}

public static class FxReportingNumerics
{
    public const string Policy="fx_reporting_leaf_half_even_18_v1";
    public const int MaximumBits=4096;
    public static SignedRatio Require(SignedRatio ratio)
    {
        if(ratio.Denominator<=0||BigInteger.Abs(ratio.Numerator).GetBitLength()>MaximumBits||ratio.Denominator.GetBitLength()>MaximumBits)
            throw Range();
        return ratio;
    }
    public static SignedRatio Multiply(SignedRatio left,SignedRatio right)=>Require(Require(left)*Require(right));
    public static SignedRatio Divide(SignedRatio left,SignedRatio right)
    {
        Require(right);
        if(right.Numerator<=0)throw new MarketDataException("fx_factor","An FX divisor must be strictly positive.");
        return Multiply(left,new(right.Denominator,right.Numerator));
    }
    public static ExactMoney Translate(ExactMoney native,ReferenceKey target,SignedRatio factor,string policy)
    {
        Select(policy);
        if(native is null||factor.Numerator<=0)throw new MarketDataException("fx_factor","Translate one native monetary leaf using a positive selected conversion rate.");
        var exact=Multiply(native.Ratio,factor);
        // The bounded exact ratio is checked before the additional 10^18 scale.
        var scaled=IntegerRounding.RoundQuotient(exact.Numerator*ExactDecimal.WorkingScale,exact.Denominator,MidpointRounding.ToEven);
        if(BigInteger.Abs(scaled).GetBitLength()>MaximumBits)throw Range();
        return ExactMoney.FromFraction(scaled,ExactDecimal.WorkingScale,target);
    }
    public static ExactMoney Sum(IEnumerable<ExactMoney> leaves,ReferenceKey currency,string policy)
    {
        Select(policy);
        if(leaves is null)throw new MarketDataException("fx_leaf","Supply the translated monetary leaves explicitly.");
        var total=BigInteger.Zero;var absolute=BigInteger.Zero;
        foreach(var leaf in leaves)
        {
            if(leaf is null||leaf.Currency!=currency)throw new MarketDataException("currency_mismatch","Reporting totals require one exact target currency.");
            var value=Require(leaf.Ratio);
            if(!value.TryScaleToInteger(ExactDecimal.WorkingScale,out var scaled))
                throw new MarketDataException("fx_leaf","Aggregate only previously quantized monetary leaves, without rounding a subtotal.");
            absolute+=BigInteger.Abs(scaled);
            if(absolute.GetBitLength()>MaximumBits)throw Range();
            total+=scaled;
        }
        return ExactMoney.FromFraction(total,ExactDecimal.WorkingScale,currency);
    }
    public static void Select(string policy)
    {if(policy!=Policy)throw new MarketDataException("fx_numeric_policy","Select the explicit 18-place, half-even reporting leaf policy.");}
    private static MarketDataException Range()=>new("fx_numeric_range","The selected FX numerical policy's exact leaf or aggregate range was exceeded.");
}
