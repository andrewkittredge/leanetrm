using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.Rates;

internal static class FxDatedCashChecks
{
    internal static int Run()
    {
        var refs=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());ReferenceKey C(string code)=>new(refs,code);
        var at=DateTimeOffset.Parse("2031-01-01T00:00:00Z");var known=at.AddDays(2);
        var curve=FxPnlFixture.Curve(C("usd"),C("cad"),at,known,"1.1","0.25","0.5625");
        var source=curve.Bundle.BaseSource with{Id=Guid.NewGuid(),Selections=[..curve.Bundle.BaseSource.Selections.Where(s=>s.Observation.Role==ObservationRole.Parameter)]};
        var owner=new AccountingPositionKey(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        var payment=new TimedCashPayment(C("usd"),at.AddDays(365));
        RecordedCashValuation Cash(CashPaymentInstrument instrument,ImmutableArray<AccountingFlow> flows)=>
            new(owner,instrument,new(ExactDecimal.Parse("100"),C("usd")),flows,RecordedCashValuation.Policy,source.Knowledge!.ContextId,known);
        var model=new CurveModel(source.Definitions,refs,[],[],[],[],[],[new(C("input"),NumericKind.Dimensionless,null,null,ExactDecimal.Parse("-1"),ExactDecimal.Parse("2"))],
            source.Selections.Select(s=>new MarketSeries(s.Input.Series,null,null,C("input"))));
        PnlPositionValue Native(CashPaymentInstrument instrument,RecordedCashValuation state)
        {
            var trade=new Trade(owner.TradeId,owner.BookId,[new(owner.BindingId,instrument,state.Quantity)]);
            var provider=instrument.Due(at)?null:new InstantCurrencyDiscounting([instrument.Payment],source,curve.Bundle.BaseMapping,RateDiscountTiming.Version);
            var setup=new ValuationSetup(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,provider)
                {BindingStates=ImmutableDictionary<MeasureBinding,IBindingValuationState>.Empty.Add(new(owner.TradeId,owner.BindingId),state)};
            var portfolio=ValuationPortfolio.FromTrades([trade],setup);
            if(portfolio.Declare(source).Single().ValueBasis!=ValuationValueBasis.CurrentPresentValue)
                throw new Exception("Native cash must declare its current-PV conversion basis.");
            return new(owner,RiskEngine.CalculateExact(RiskEngine.Prepare(model,source,[portfolio]),[],RiskEngine.ExactNumericalPolicy)
                .Groups.Single().BaseValues.Single().Value);
        }
        FxDatedCashValue Project(CashPaymentInstrument instrument,RecordedCashValuation state)=>
            FxDatedCash.Project(instrument,state,source,Native(instrument,state),C("cad"),curve,false,FxDatedCash.Policy,FxReportingNumerics.Policy);
        var future=Project(payment,Cash(payment,[]));
        Equal(future.NativePresentValue,"80");Equal(future.FutureNominal!,"137.382458539921354018");
        Equal(future.PresentValue,"87.924773465549666572");
        if(future.DueAt!=payment.PaymentAt||future.State!="future_unpaid")throw new Exception("Dated cash lost its contractual maturity.");
        var overdue=new TimedCashPayment(C("usd"),at.AddDays(-1));
        var due=Project(overdue,Cash(overdue,[]));
        Equal(due.PresentValue,"109.905966831937083215");
        if(due.FutureNominal is not null||due.DueAt!=overdue.PaymentAt||due.State!="due_unpaid")throw new Exception("Overdue cash moved its due date or created a backward forward.");
        var paid=new AccountingFlow(Guid.NewGuid(),1,owner,at,at,ExactMoney.Parse("100",C("usd")),AccountingFlowKind.EconomicCash);
        var paidState=Cash(overdue,[paid]);
        var settled=FxDatedCash.Project(overdue,paidState,source,Native(overdue,paidState),C("cad"),null,false,FxDatedCash.Policy,FxReportingNumerics.Policy);
        Equal(settled.PresentValue,"0");
        if(settled.State!="paid"||settled.Quote is not null)throw new Exception("Fully paid cash demanded FX inputs or retained an unpaid balance.");
        var partial=Project(payment,Cash(payment,[paid with{Amount=ExactMoney.Parse("25",C("usd"))}]));
        Equal(partial.NativeOutstanding,"75");Equal(partial.NativePresentValue,"60");
        // Native quantity and payments are applied once, at their owned binding.
        if(partial.PresentValue!=FxReportingNumerics.Translate(ExactMoney.Parse("60",C("usd")),C("cad"),curve.At(at).Factor,FxReportingNumerics.Policy))
            throw new Exception("Forward PV disagreed with translating the independent native remaining PV.");
        var originalKnowledge=known;known=known.AddDays(1);source=source.WithKnowledge(Guid.NewGuid(),known);
        var restated=Project(payment,Cash(payment,[]));
        Equal(restated.PresentValue,"87.924773465549666572");
        if(restated.Quote!.Fixing.Snapshot.Knowledge!.KnownAt!=originalKnowledge)
            throw new Exception("Restated cash relabelled the retained FX bundle's original input cutoff.");
        Console.WriteLine("PASS recorded FX cash: nonzero foreign rates, one-year forward/PV, partial payment, overdue original date and paid exclusion.");
        return 1;
    }
    private static void Equal(ExactMoney amount,string expected)
    {if(amount.ToExactString()!=expected)throw new Exception($"Expected {expected}, got {amount.ToExactString()}.");}
}
