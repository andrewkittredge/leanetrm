using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;

internal static class FxFuturesLifecycleChecks
{
    internal static int Run()
    {
        foreach(var currency in new[]{"usd","eur","gbp","cad"})
        foreach(var restated in new[]{false,true})Run(currency,restated);
        Console.WriteLine("PASS FX futures lifecycle: USD/EUR/GBP/CAD, original/restated knowledge, final margin, unpaid/partial/full payment and signed nonunit lots through native PV.");
        return 1;
    }
    private static void Run(string currency,bool restated)
    {
        var refs=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());var revision=new DefinitionRevision(refs.CatalogId,Guid.NewGuid());
        ReferenceKey R(string code)=>new(refs,code);ExactDecimal D(string s)=>ExactDecimal.Parse(s);
        var at=DateTimeOffset.Parse("2031-01-01T16:00:00Z");var expiry=at.AddDays(2);var paidAt=expiry.AddDays(1);var later=paidAt.AddDays(3);
        var key=new ContractKey(revision,Guid.NewGuid());var series=new SeriesKey(revision,Guid.NewGuid());var curve=new CurveKey(revision,"synthetic_index_"+currency);
        var quote=new QuoteSpecification(R("quote_"+currency),QuoteKind.Outright,R(currency),R("quantity"),D("1"),D("0.01"),D("0.01"),D("-100"),D("100"));
        var contract=new MarketContract(key,ContractKind.Future,new(2031,2,1),new(2031,3,1),expiry,R("future"));
        var terms=new FuturesSeriesSpecification(R("future"),quote.Quantity,quote.Currency,D("1"),D("0.01"),R("location"),R("uniform"),
            contract.DeliveryFrom,contract.DeliveryTo,expiry,quote.Quantity,D("40"),LotBasis.FixedTotal,at.AddDays(-2),"cash");
        var model=new CurveModel(revision,refs,[new(quote.Quantity,R("commodity"),R("basis"),R("unit"),R("dimension"))],[quote],[contract],
            [new(curve,quote.Key,R("location"),R("uniform"),new(SettlementKind.FutureSeries,null,null),CurveRule.Direct,[key],[],ObservationRole.DailySettlement,R("source"),null)],
            [terms],[],[new(series,key,quote.Key,null)]);
        var market=new FuturesMarketBinding(Guid.NewGuid(),new(curve,key),contract,terms,quote,"cash",FuturesMarketBinding.Implementation);
        foreach(var sign in new[]{1,-1})
        {
            var binding=Guid.NewGuid();var tradeId=Guid.NewGuid();var book=Guid.NewGuid();var context=Guid.NewGuid();
            var holding=FuturesExecution.Bind(binding,market,D((2*sign).ToString()),new(D("3"),quote),at.AddDays(-1),FuturesSettlementState.Unprocessed);
            var native=new FuturesMarginState(tradeId,binding,book,holding.Quantity,terms.Key,ExactUnitPrice.Parse("3",PriceUnit.FromQuote(quote)),at.AddDays(-1),at.AddDays(-1),
                FuturesMarginState.Version,FuturesMarginStatus.Open,null,context,later,1,1);
            MarketSnapshot Snapshot(DateTimeOffset when,DateTimeOffset known,string price,bool final=false)
            {
                var observation=new MarketObservation(new(refs.CatalogId,Guid.NewGuid()),series,R("source"),final?ObservationRole.FinalContractSettlement:ObservationRole.DailySettlement,
                    PublicationState.Final,when,D(price));
                return new MarketSnapshot(Guid.NewGuid(),revision,when,when,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
                    [new(new(series,final?InputUse.FrozenFact:InputUse.Variable),observation)]).WithKnowledge(context,known);
            }
            var settlementSource=Snapshot(expiry,expiry,"3.3",true);
            var fact=market.Instrument.ResolveSettlementFact(market,curve,model,settlementSource,settlementSource.Selections[0].Observation.Key,expiry,expiry,true);
            var final=FuturesMargin.Determine(native with{KnownThrough=expiry},market,fact,expiry,expiry,paidAt,
                new(quote.Currency,D("0.01"),CashTieRule.ToEven,CashRoundingStage.PaymentTotal),FuturesMargin.HeldBindingRounding,true);
            if(final.Variation.Amount!=D((24*sign).ToString()))throw new Exception("Independent final-margin oracle failed.");
            var settled=native with{SettledBasis=final.Basis.Price,SettledAt=expiry,Status=FuturesMarginStatus.FinalMarginDetermined,
                LatestSettlement=fact,KnownAt=expiry,StateRevision=2,PublicationOrder=2};
            var cashBinding=Guid.NewGuid();var cash=new TimedCashPayment(quote.Currency,paidAt);
            var occurrence=new FuturesMarginOccurrence(Guid.NewGuid(),expiry,paidAt,FuturesMarginPhase.Final);
            var marginPolicy=new FuturesMarginPolicy(Guid.NewGuid(),1,key,curve,at.AddDays(-2),expiry.AddDays(1),[occurrence],
                new(quote.Currency,D("0.01"),CashTieRule.ToEven,CashRoundingStage.PaymentTotal),FuturesMargin.HeldBindingRounding,FuturesMarginOpening.IncludeOpeningInstant,FuturesMarginPolicy.Version);
            var marginTerms=market.Instrument.ProposeMarginTerms(new(tradeId,book,[holding]),binding,marginPolicy,model,Snapshot(at,at,"3.2"));
            var cashOwner=new AccountingPositionKey(tradeId,cashBinding,book);
            var firstPayment=new AccountingFlow(Guid.NewGuid(),1,cashOwner,paidAt,paidAt,ExactMoney.Parse((10*sign).ToString(),quote.Currency),AccountingFlowKind.EconomicCash);
            var secondPayment=new AccountingFlow(Guid.NewGuid(),1,cashOwner,paidAt.AddDays(1),paidAt.AddDays(1),ExactMoney.Parse((14*sign).ToString(),quote.Currency),AccountingFlowKind.EconomicCash);
            FxPnlPoint Point(DateTimeOffset when,bool hasMargin)
            {
                var known=restated?later:when;var snapshot=Snapshot(when,known,hasMargin?"3.3":"3.2");
                var flows=new[]{firstPayment,secondPayment}.Where(f=>f.KnownAt<=known).ToImmutableArray();
                var instruments=hasMargin?ImmutableArray.Create(holding,new TradeInstrument(cashBinding,cash,new(final.Variation.Amount,quote.Currency))):[holding];
                var trade=new Trade(tradeId,book,instruments);
                var states=ImmutableDictionary<MeasureBinding,IBindingValuationState>.Empty.Add(new(tradeId,binding),(hasMargin?settled:native) with{KnownThrough=known});
                if(hasMargin)states=states.Add(new(tradeId,cashBinding),new RecordedCashValuation(trade,cashBinding,flows,RecordedCashValuation.Policy,context,known));
                var setup=new ValuationSetup(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty.Add(market.Instrument.Id,market),
                    new ExplicitDiscounting(D("1"),DiscountFactorSource.Explicit)){BindingStates=states,
                    FuturesValueBindings=ImmutableDictionary<MeasureBinding,FuturesMarginValueBinding>.Empty.Add(new(tradeId,binding),
                        new(marginTerms,hasMargin?[occurrence.Id]:[],FuturesMarginValueBinding.FlatReference))};
                var value=RiskEngine.CalculateExact(RiskEngine.Prepare(model,snapshot,[ValuationPortfolio.FromTrades([trade],setup)]),[],RiskEngine.ExactNumericalPolicy,detail:RiskDetail.Holdings);
                var positions=value.Groups.SelectMany(g=>g.BasePositions).Select(p=>new PnlPositionValue(new(p.TradeId,p.BindingId,p.BookId),p.Value)).ToImmutableArray();
                var point=new PnlAccountingPoint(context,snapshot.Id,when,known,positions,flows,PnlAccountingCoverage.Complete);
                return new(point,positions.ToImmutableDictionary(p=>p.Position,_=>FxPnlValueBasis.CurrentPresentValue));
            }
            var opening=Point(at,false);var determined=Point(expiry,true);var partial=Point(paidAt,true);var paid=Point(paidAt.AddDays(1),true);
            FxPnlReport Compare(FxPnlPoint first,FxPnlPoint last)
            {
                var queries=new[]{first,last}.SelectMany(p=>p.Accounting.Positions.Select(v=>new FxPnlRateQuery(v.RemainingValue.Currency,p.Accounting.At,p.Accounting.KnownAt,FxPnlRateUse.Endpoint))
                    .Concat(p.Accounting.Flows.Where(f=>f.EffectiveAt<=p.Accounting.At).Select(f=>new FxPnlRateQuery(f.Amount.Currency,f.EffectiveAt,p.Accounting.KnownAt,FxPnlRateUse.Cash)))).Distinct();
                var rates=queries.Where(q=>q.Currency!=R("usd")).Select(q=>KeyValuePair.Create(q,FxPnlFixture.Rate(q.Currency,R("usd"),q.At,q.KnownAt,"1.1")));
                return FxReportingPnl.Compare(first,last,new(R("usd"),FxReportingNumerics.Policy,rates));
            }
            var move=Compare(opening,determined);var nativePnl=move.Native.Positions.Select(p=>p.EconomicPnl).Aggregate((a,b)=>a.Add(b));
            Equal(nativePnl,(8*sign).ToString());Equal(move.Total!.EconomicPnl,currency=="usd"?(8*sign).ToString():(sign>0?"8.8":"-8.8"));
            Equal(Compare(determined,partial).Total!.EconomicPnl,"0");Equal(Compare(partial,paid).Total!.EconomicPnl,"0");
            Equal(Compare(determined,paid).Total!.EconomicPnl,"0");
        }
    }
    private static void Equal(ExactMoney value,string expected)
    {if(value.ToExactString()!=expected)throw new Exception($"Expected {expected}, got {value.ToExactString()}.");}
}
