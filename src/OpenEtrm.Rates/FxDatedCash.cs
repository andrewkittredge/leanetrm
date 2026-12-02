using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Rates;

public sealed record FxDatedCashValue(AccountingPositionKey Position,DateTimeOffset DueAt,string State,
    ExactMoney NativeOutstanding,ExactMoney NativePresentValue,ExactMoney? FutureNominal,ExactMoney PresentValue,
    FxForwardQuote? Quote,FxForwardQuote? ImmediateQuote,string Policy,string NumericalPolicy);

// A reporting projection over an existing paid-state membership and its native
// Instrument/Side PV. This consumer never replaces the native cash pricer.
public static class FxDatedCash
{
    public const string Policy="fx_recorded_cash_future_nominal_and_current_pv_v1";
    public static FxDatedCashValue Project(CashPaymentInstrument instrument,RecordedCashValuation state,
        MarketSnapshot source,PnlPositionValue native,ReferenceKey target,FxForwardCurve? curve,bool inverse,string policy,string numericalPolicy)
    {
        FxReportingNumerics.Select(numericalPolicy);
        if(policy!=Policy||instrument is null||state is null||source?.Knowledge is not {} knowledge||native is null||
            native.Position!=state.Position||native.RemainingValue.Currency!=instrument.Currency||native.UnassessedDays!=0||
            state.InstrumentId!=instrument.Id||state.SourceContextId!=knowledge.ContextId||state.KnownThrough<knowledge.KnownAt)
            throw new MarketDataException("fx_cash_context","Supply the exact recorded cash membership, complete native current PV and its captured context.");
        var outstanding=state.Outstanding(source);var due=instrument.Due(source.ValuationAt);
        var zero=ExactMoney.Parse("0",target);
        if(outstanding.Numerator=="0")
        {
            if(native.RemainingValue.Numerator!="0")throw new MarketDataException("fx_cash_value","Fully paid cash must have no native remaining value.");
            return new(state.Position,instrument.PaymentAt,"paid",outstanding,native.RemainingValue,null,zero,null,null,policy,numericalPolicy);
        }
        FxForwardQuote? immediate=null,future=null;SignedRatio spotFactor=new(1,1),forwardFactor=new(1,1);
        if(instrument.Currency!=target)
        {
            if(curve is null)throw new MarketDataException("fx_rate_missing","Unpaid foreign cash requires its explicitly selected current FX bundle.");
            if(curve.Anchor!=source.ValuationAt||
                (inverse?curve.Fixing.Pair.QuoteCurrency:curve.Fixing.Pair.BaseCurrency)!=instrument.Currency||
                (inverse?curve.Fixing.Pair.BaseCurrency:curve.Fixing.Pair.QuoteCurrency)!=target)
                throw new MarketDataException("fx_cash_context","Cash translation requires the exact ordered currency path and current valuation/knowledge context.");
            immediate=curve.At(source.ValuationAt);
            spotFactor=FxReportingRate.FromQuote(immediate,inverse,knowledge.KnownAt).Factor;
            if(!due)
            {
                future=curve.At(instrument.PaymentAt);
                forwardFactor=FxReportingRate.FromQuote(future,inverse,knowledge.KnownAt).Factor;
                // A deterministic cash PV may use this forward only under the
                // same funding factors. A scalar unit discount is not inferred.
                var funding=inverse?future.QuoteMaturity:future.BaseMaturity;
                if(native.RemainingValue!=outstanding.Scale(funding.Factor))
                    throw new MarketDataException("fx_cash_funding","Native cash PV and the selected FX bundle require compatible funding factors.");
            }
        }
        if(due&&native.RemainingValue!=outstanding)
            throw new MarketDataException("fx_cash_value","The selected due-unpaid cash contract retains its native outstanding nominal value.");
        return new(state.Position,instrument.PaymentAt,due?"due_unpaid":"future_unpaid",outstanding,native.RemainingValue,
            due?null:FxReportingNumerics.Translate(outstanding,target,forwardFactor,numericalPolicy),
            FxReportingNumerics.Translate(native.RemainingValue,target,spotFactor,numericalPolicy),future,immediate,policy,numericalPolicy);
    }
}
