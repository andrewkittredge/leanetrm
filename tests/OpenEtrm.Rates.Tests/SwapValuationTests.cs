using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Risk;
using OpenEtrm.MarketData.Trading;
using Xunit;

namespace OpenEtrm.Rates.Tests;

public sealed class SwapValuationTests
{
    private readonly DefinitionRevision revision = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ReferenceRevision reference = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly QuoteSpecification quote;
    private readonly MarketContract contract;
    private readonly Curve curve;
    private readonly MarketSeries commodity;
    private readonly SeriesKey left;
    private readonly SeriesKey right;
    private readonly CurveModel model;
    private readonly MarketSnapshot snapshot;
    private readonly DateTimeOffset payment = At("2021-02-18T12:00:00Z");
    private readonly Quantity unit;
    private readonly IndexFixing fixing;
    private readonly FinancialSwapInstrument instrument;
    private readonly CurrencyDiscountCurve mapping;
    private readonly FixedSide fixedSide;
    private readonly FloatingSide floating;
    private readonly FinancialSwapValue value;

    public SwapValuationTests()
    {
        quote = new QuoteSpecification(R("outright"), QuoteKind.Outright, R("currency"), R("energy"),
            ExactDecimal.Parse("1"), ExactDecimal.Parse("0.01"), ExactDecimal.Parse("0.01"),
            ExactDecimal.Parse("-1000"), ExactDecimal.Parse("1000"));
        contract = new MarketContract(new(revision, Guid.NewGuid()), ContractKind.Forward,
            new(2021, 1, 1), new(2021, 2, 1), At("2021-02-01T00:00:00Z"), null);
        curve = new Curve(new(revision, "monthly"), quote.Key, R("location"), R("uniform"),
            new(SettlementKind.Index, R("index"), null), CurveRule.Direct, [contract.Key], [],
            ObservationRole.TraderMark, R("source"), null);
        commodity = new MarketSeries(new(revision, Guid.NewGuid()), contract.Key, quote.Key, null);
        left = new SeriesKey(revision, Guid.NewGuid()); right = new SeriesKey(revision, Guid.NewGuid());
        model = new CurveModel(revision, reference,
            [new(R("energy"), R("gas"), R("energy_basis"), R("energy_unit"), R("energy_dimension"))],
            [quote], [contract], [curve], [],
            [new(R("rate"), NumericKind.Dimensionless, null, null, ExactDecimal.Parse("-0.1"), ExactDecimal.Parse("1"))],
            [commodity, new(left, null, null, R("rate")), new(right, null, null, R("rate"))]);
        snapshot = new MarketSnapshot(Guid.NewGuid(), revision, At("2020-12-18T16:00:00Z"),
            At("2020-12-18T16:00:00Z"), InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [Selection(commodity.Key, "3.1", ObservationRole.TraderMark), Selection(left, "0.1", ObservationRole.Parameter),
                Selection(right, "0.2", ObservationRole.Parameter)]);
        unit = new Quantity(ExactDecimal.Parse("1"), quote.Quantity);
        fixing =new IndexFixing(R("index"),quote.Key,contract.DeliveryFrom,contract.DeliveryTo,
            At("2020-12-31T12:00:00Z"),commodity.Key,R("source"),IndexFixing.SupportedImplementation);
        instrument = new FinancialSwapInstrument(Guid.NewGuid(), [
            new(new FixedSide(Guid.NewGuid(), new UnitPrice(ExactDecimal.Parse("3"), quote), unit,
                contract.DeliveryFrom, contract.DeliveryTo, payment, FixedSide.Implementation,quote,SyntheticSideCalendars.Dated(false)), ExactDecimal.Parse("-1")),
            new(new FloatingSide(Guid.NewGuid(), PriceSettlementSelection.CurveTarget(R("index")), quote, unit, contract.DeliveryFrom, contract.DeliveryTo,
                [fixing], payment, FloatingAveraging.MonthlyIndexPrice,
                [new(new(curve.Key, contract.Key), contract)], FloatingSide.IndexedImplementation,SyntheticSideCalendars.Dated(true,null,null)), ExactDecimal.Parse("1"))], FinancialSwapInstrument.Implementation, true);
        mapping = new CurrencyDiscountCurve(Guid.NewGuid(), quote.Currency,
            new(new(revision, "discount"), quote.Currency, R("source"), RateConventionSet.Parse("actual_365_fixed","simple","log_linear_discount","none","decimal_per_year"), [new("Jan", left, new(2021, 1, 18)), new("Mar", right, new(2021, 3, 18))], Guid.NewGuid(), 1));
        fixedSide = (FixedSide)instrument.Sides[0].Side;
        floating = (FloatingSide)instrument.Sides[1].Side;
        value = Price(snapshot, true, mapping);
    }

    private ReferenceKey R(string code) => new(reference, code);
    private SelectedObservation Selection(SeriesKey key, string price, ObservationRole role) =>
        new(new(key, InputUse.Variable), new(new(revision.CatalogId, Guid.NewGuid()), key, R("source"),
            role, PublicationState.Final, At("2020-12-18T12:00:00Z"), ExactDecimal.Parse(price)));
    private FinancialSwapValue Price(MarketSnapshot context, bool discounting, CurrencyDiscountCurve? selected) =>
        FinancialSwapValuation.Price(new FinancialSwapInstrument(Guid.NewGuid(), instrument.Sides, FinancialSwapInstrument.Implementation, discounting), model.Build(context, instrument.Dependencies),
            new(ExactDecimal.Parse("100"), quote.Quantity), discounting, selected);

    [Fact(DisplayName = "independent side rates: fixed/floating preserves its published single-side pricing binding identity")]
    public void FixedFloatingKeepsItsSingleSidePricingBindingIdentity()
    {
        Assert.False(instrument.PricingBindingIdentity!=instrument.Floating.PricingBindingIdentity, "Existing fixed/floating binding changed.");
    }

    [Fact(DisplayName = "independent side rates: a connected custom monthly projection keeps rational schedule cash and discount evidence")]
    public void ConnectedCustomMonthlyProjectionKeepsRationalCashAndDiscountEvidence()
    {
        var fix=new IndexFixing(R("index"),quote.Key,contract.DeliveryFrom,contract.DeliveryTo,At("2021-01-01T12:00:00Z"),commodity.Key,R("source"),IndexFixing.SupportedImplementation);
        var custom=new FloatingSide(Guid.NewGuid(),PriceSettlementSelection.CurveTarget(R("index")),quote,unit,contract.DeliveryFrom,contract.DeliveryTo,[fix],payment,
            FloatingAveraging.MonthlyIndexPrice,[new(new(curve.Key,contract.Key),contract)],FloatingSide.IndexedImplementation,SyntheticSideCalendars.Dated(true,null,null))
            .WithCustomProjection(new(revision.CatalogId,Guid.NewGuid(),1,"mean",0,"single_output_position_v1","published_custom_curve_projection_v1"));
        var swap=new FinancialSwapInstrument(Guid.NewGuid(),[new(fixedSide,ExactDecimal.Parse("-1")),new(custom,ExactDecimal.Parse("1"))],FinancialSwapInstrument.Implementation,false);
        var market=model.Build(snapshot,[new(curve.Key,contract.Key)], cancellation: TestContext.Current.CancellationToken);
        var context=new ResolvedCalculationContext(snapshot.Id,"synthetic-connected-swap",snapshot.ValuationAt,snapshot.MarketCutoff,snapshot.MarketCutoff,snapshot.MarketCutoff);
        var sourcePoint=new ConnectedCurvePoint(new(curve.Key,Guid.NewGuid()),contract.DeliveryFrom,contract.DeliveryTo,PriceUnit.FromQuote(quote),
            new ConnectedSource(new(curve.Key,contract.Key),new(commodity.Key,InputUse.Variable),snapshot.Selections[0].Observation,quote,commodity),contract);
        // 3.1 / 3 = 31/30, so receive 31/30 and pay 3 gives -59/30.
        var customCurve=new CurveKey(revision,"synthetic_custom_monthly");
        var zeroKey=new CurveKey(revision,"synthetic_zero");
        var zero=new ConnectedCurvePoint(new(zeroKey,Guid.NewGuid()),contract.DeliveryFrom,contract.DeliveryTo,sourcePoint.Unit,
            new ConnectedWeightedSum([new(CurvePointReference.Exact(sourcePoint.Key),default(ExactDecimal))]));
        var output=new ConnectedCurvePoint(new(customCurve,Guid.NewGuid()),contract.DeliveryFrom,contract.DeliveryTo,sourcePoint.Unit,
            new ConnectedWeightedMean([new(CurvePointReference.Exact(sourcePoint.Key),ExactDecimal.Parse("1")),new(CurvePointReference.Exact(zero.Key),ExactDecimal.Parse("2"))]));
        var plan=ConnectedCurves.Compile([new(curve.Key,[sourcePoint]),new(zeroKey,[zero]),new(customCurve,[output])],[output.Key],context,new VisibleConnectedCurves(), cancellation: TestContext.Current.CancellationToken);
        var connected=ConnectedValuation.Prepare(ConnectedScenario.Base(plan, cancellation: TestContext.Current.CancellationToken),snapshot, cancellation: TestContext.Current.CancellationToken);
        var bindings=ImmutableDictionary<CurveRequest,CurvePointKey>.Empty.Add(custom.Dependencies.Single(),output.Key);
        var result=FinancialSwapValuation.Evaluate(swap,connected,bindings,market,null, cancellation: TestContext.Current.CancellationToken);
        Assert.False(result.Instrument.PresentValue.Numerator!="-59"||result.Instrument.PresentValue.Denominator!="30", "Custom schedule PV was rounded or bypassed.");
        var cash=result.Sides.Single(side=>side.Contribution.Value.SideId==custom.Id).Payments.Single();
        Assert.False(cash.Cashflow.CashAmount.Numerator!="31"||cash.Cashflow.CashAmount.Denominator!="30"||cash.Discount.Enabled||
            result.Instrument.ScenarioId!=connected.Scenario.Id,
            "Connected exact cash, discount or scenario evidence was lost.");
        var scaled=result.Scale(unit);
        Assert.False(scaled.ExactPresentValue.Numerator!="-59"||scaled.ExactPresentValue.Denominator!="30"||scaled.NumericalPolicy!=FinancialSwapValue.ExactPolicy, "Trade scaling must retain the exact rational PV.");
        Rejects.Code("precision_loss",()=>{_ = scaled.PresentValue;});
        var multiplier=new NumericValue(ExactDecimal.Parse("0.1"),new(R("rate"),NumericKind.Dimensionless,null,null,ExactDecimal.Parse("-0.1"),ExactDecimal.Parse("1")));
        var scaledCurve=new CurveKey(revision,"synthetic_scaled_source");
        var scaledPoint=new ConnectedCurvePoint(new(scaledCurve,Guid.NewGuid()),contract.DeliveryFrom,contract.DeliveryTo,sourcePoint.Unit,
            new ConnectedBuiltCurve(CurveRule.ScaleAdd,CurvePointReference.Exact(sourcePoint.Key),CurvePointReference.Exact(zero.Key),multiplier,
                new(new(left,InputUse.Variable),new(left,null,null,R("rate")),snapshot.Selections[1].Observation),quote,
                new(snapshot.Id,snapshot.ValuationAt,snapshot.MarketCutoff,snapshot.SelectionPolicy,InputUse.Variable,false),CurveModel.NumericalPolicy),contract);
        var weightedOutput=output with{Expression=new ConnectedWeightedMean([new(CurvePointReference.Exact(scaledPoint.Key),ExactDecimal.Parse("1")),new(CurvePointReference.Exact(zero.Key),ExactDecimal.Parse("2"))])};
        var scaledPlan=ConnectedCurves.Compile([new(curve.Key,[sourcePoint]),new(zeroKey,[zero]),new(scaledCurve,[scaledPoint]),new(customCurve,[weightedOutput])],
            [output.Key],context,new VisibleConnectedCurves(), cancellation: TestContext.Current.CancellationToken);
        var scaledResult=FinancialSwapValuation.Evaluate(swap,ConnectedValuation.Prepare(ConnectedScenario.Base(scaledPlan, cancellation: TestContext.Current.CancellationToken),snapshot, cancellation: TestContext.Current.CancellationToken),bindings,market,null, cancellation: TestContext.Current.CancellationToken);
        var price=scaledResult.Sides.Single(side=>side.Contribution.Value.SideId==custom.Id).Payments.Single().Cashflow.Prices.Single();
        Assert.False(price.ExactPrice.Numerator!="31"||price.ExactPrice.Denominator!="300"||
            !price.Lineage.SetEquals(new[]{snapshot.Selections[0].Observation.Key,snapshot.Selections[1].Observation.Key}),
            "A typed source multiplier must retain its exact numerical result and observation lineage.");
    }

    [Fact(DisplayName = "independent side rates: independent side PVs preserve the common-payment high-precision trade oracle")]
    public void IndependentSidePvsPreserveTheTradeOracle()
    {
        Assert.False(value.PresentValue.Amount.ToString() != "9.71118981067694871" || value.Sides.Length != 2 ||
            value.Instrument.Sides.Length != 2 || value.Quantity.Amount.ToString() != "100",
            "Incorrect independently summed trade PV");
        var fixedValue = (PaymentSideValuation)value.Sides[0].Contribution.Value; var floatValue = (PaymentSideValuation)value.Sides[1].Contribution.Value;
        Assert.False(fixedValue.Payments.Single().CashAmount.ToMoney().Amount.ToString() != "3" ||
            floatValue.Payments.Single().CashAmount.ToMoney().Amount.ToString() != "3.1" ||
            value.Instrument.Sides[0].Coefficient.ToString() != "-1" || value.Instrument.Sides[1].Coefficient.ToString() != "1",
            "Trade quantity or direction entered side valuation");
        Rejects.Code("precision_loss", () => floatValue.PresentValue.ToMoney());
        Assert.False(value.Instrument.PresentValue.Scale(ExactDecimal.Parse("100")).ToMoney() != value.PresentValue, "Trade quantity was not applied once after signed side PV aggregation");
    }

    [Fact(DisplayName = "independent side rates: each side retains the actual valued schedule with its own lookup and payment identity")]
    public void EachSideRetainsItsValuedScheduleLookupAndPaymentIdentity()
    {
        var row = value.Sides[1].Payments.Single().Cashflow;
        Assert.False(row.Plan.Key.SideId != floating.Id || row.Plan.PaymentAt != payment || row.Plan.Currency != quote.Currency ||
            row.Prices.Single().Price.Value.ToString() != "3.1" ||
            row.Prices.Single().Term.Lookup?.Market != new CurveRequest(curve.Key, contract.Key) ||
            row.Prices.Single().Lineage.Single() != snapshot.Selections[0].Observation.Key ||
            row.Plan.FirstFixingAt is not null || row.Prices.Single().Term.Lookup?.Fixing != fixing || row.Plan.Averaging != FloatingAveraging.MonthlyIndexPrice ||
            value.Sides[1].Contribution.Value.Snapshot != snapshot,
            "Floating side lost its actual schedule or exact lookup evidence");
        Assert.False(value.Sides[0].Contribution.Value.Schedule.Implementation != FixedSide.Implementation ||
            value.Sides[1].Contribution.Value.Schedule.Implementation != FloatingSide.IndexedImplementation ||
            value.Sides[0].Contribution.Value.NumericalPolicy != SideValuation.Policy || value.NumericalPolicy != FinancialSwapValue.ExactPolicy,
            "Missing side model or numerical policy");
    }

    [Fact(DisplayName = "independent side rates: each payment retains currency default curve definition and actual pillar inputs")]
    public void EachPaymentRetainsItsDiscountCurveAndPillarInputs()
    {
        foreach (var side in value.Sides)
        {
            var row = side.Payments.Single(); var discount = row.Discount;
            Assert.False(discount.MappingId != mapping.Id || discount.Curve != mapping.Definition.Key || discount.Definition != mapping.Definition ||
                discount.Currency != quote.Currency || discount.Snapshot != snapshot || discount.Pillars.Length != 2 ||
                discount.Pillars[0].Maturity != new DateOnly(2021, 1, 18) || discount.Pillars[0].Mark != "0.1" ||
                discount.Pillars[0].DiscountFactor != "0.991578375441456126" || discount.Pillars[1].Maturity != new DateOnly(2021, 3, 18) ||
                discount.Pillars[1].DiscountFactor != "0.953002610966057441" ||
                discount.Factor.ToString() != "0.971118981067694871" || row.Cashflow.PaymentDiscount.DiscountFactor != discount.Factor,
            "Side payment lost discount construction evidence");
        }
    }

    [Fact(DisplayName = "independent side rates: independent payment dates use different DFs before instrument aggregation")]
    public void IndependentPaymentDatesUseDifferentFactors()
    {
        var laterFixed = new FixedSide(Guid.NewGuid(), ((FlatPrice)fixedSide.Price).Price, unit, contract.DeliveryFrom,
            contract.DeliveryTo, At("2021-03-18T12:00:00Z"), FixedSide.Implementation,quote,SyntheticSideCalendars.Dated(false));
        var separate = new FinancialSwapInstrument(Guid.NewGuid(), [new(laterFixed, ExactDecimal.Parse("-1")),
            new(floating, ExactDecimal.Parse("1"))], FinancialSwapInstrument.Implementation, true);
        var result = FinancialSwapValuation.Price(separate, model.Build(snapshot, separate.Dependencies, cancellation: TestContext.Current.CancellationToken),
            new(ExactDecimal.Parse("100"), quote.Quantity), true, mapping);
        Assert.False(result.PresentValue.Amount.ToString() != "15.14610084116817771" ||
            result.Sides[0].Payments.Single().Discount.Factor.ToString() != "0.953002610966057441" ||
            result.Sides[1].Payments.Single().Discount.Factor.ToString() != "0.971118981067694871" ||
            result.Sides[0].Payments.Single().Discount.Pillars.Length != 1,
            "Side payment dates were netted or shared a DF");
        Rejects.Code("swap_valuation", () => separate.Price(model.Build(snapshot, separate.Dependencies), unit,
            ExactDecimal.Parse("0.95"), FinancialSwapInstrument.Discounted));
    }

    [Fact(DisplayName = "independent side rates: standalone rate curve and fixed-side path reject conflicting observation identities")]
    public void ConflictingObservationIdentitiesAreRejected()
    {
        var conflict = snapshot with { Selections = snapshot.Selections.SetItem(2, snapshot.Selections[2] with {
            Observation = snapshot.Selections[2].Observation with { Key = snapshot.Selections[1].Observation.Key } }) };
        Rejects.Code("observation_conflict", () => new ZeroRateCurve(mapping.Definition).Build(conflict));
        Rejects.Code("observation_conflict", () => new CurrencyDefaultDiscounting([fixedSide.GenerateDatedSchedule()], conflict, true, mapping));
    }

    [Fact(DisplayName = "independent side rates: standalone fixed side needs rate inputs but no built commodity data")]
    public void StandaloneFixedSideNeedsNoCommodityData()
    {
        var source = new CurrencyDefaultDiscounting([fixedSide.GenerateDatedSchedule()], snapshot, true, mapping);
        var independent = fixedSide.PV(new SideValuationContext(snapshot, source));
        Assert.False(independent.PresentValue != value.Sides[0].Contribution.Value.PresentValue, "Fixed side depended on an instrument or commodity market");
        Rejects.Code("discount_context", () => fixedSide.PV(new SideValuationContext(snapshot with { ValuationAt = snapshot.ValuationAt.AddMinutes(1) }, source)));
    }

    [Fact(DisplayName = "independent side rates: the same standalone side remains unchanged under a reversed instrument membership")]
    public void StandaloneSideIsUnchangedUnderAReversedMembership()
    {
        var reverse = new FinancialSwapInstrument(Guid.NewGuid(), [new(fixedSide, ExactDecimal.Parse("1")),
            new(floating, ExactDecimal.Parse("-1"))], FinancialSwapInstrument.Implementation, true);
        var result = FinancialSwapValuation.Price(reverse, model.Build(snapshot, reverse.Dependencies, cancellation: TestContext.Current.CancellationToken),
            new(ExactDecimal.Parse("100"), quote.Quantity), true, mapping);
        Assert.False(result.PresentValue.Amount.ToString() != "-9.71118981067694871" ||
            result.Sides[0].Contribution.Value.PresentValue != value.Sides[0].Contribution.Value.PresentValue ||
            result.Sides[1].Contribution.Value.PresentValue != value.Sides[1].Contribution.Value.PresentValue,
            "A membership changed shared side PV semantics");
    }

    [Fact(DisplayName = "independent side rates: changed rate inputs under the same snapshot identity reprice both independent sides")]
    public void ChangedRateInputsRepriceBothSides()
    {
        var changed = snapshot with { Selections = snapshot.Selections.SetItem(1, Selection(left, "0.11", ObservationRole.Parameter)) };
        Assert.False(Price(changed, true, mapping).PresentValue == value.PresentValue, "Snapshot identity incorrectly reused a prior side PV");
    }

    [Fact(DisplayName = "independent side rates: explicit undiscounted valuation bypasses missing rates independently on both sides")]
    public void UndiscountedValuationBypassesMissingRates()
    {
        var noRates = snapshot with { Selections = [snapshot.Selections[0]] };
        var result = Price(noRates, false, null);
        Assert.False(result.PresentValue.Amount.ToString() != "10" || result.Sides.Any(s => s.Payments.Any(p =>
            p.Discount.Enabled || p.Discount.MappingId is not null || p.Discount.Observations.Length != 0 ||
            p.Cashflow.PaymentDiscount.Source != DiscountFactorSource.Undiscounted)),
            "An undiscounted side unexpectedly consumed rate inputs");
    }

    [Fact(DisplayName = "independent side rates: an overdue payment reports its lifecycle rejection before any currency-default discount lookup")]
    public void OverduePaymentReportsItsLifecycleRejectionFirst()
    {
        // No market input is requested: only the order of the two guards is under test.
        var due = snapshot with { ValuationAt = payment.AddDays(1), MarketCutoff = payment.AddDays(1) };
        var market = model.Build(due, [], cancellation: TestContext.Current.CancellationToken);
        foreach (var (discounting, selected) in new[] { (false, (CurrencyDiscountCurve?)null), (true, mapping) })
        {
            var swap = new FinancialSwapInstrument(Guid.NewGuid(), instrument.Sides, FinancialSwapInstrument.Implementation, discounting);
            Rejects.Code("side_payment_due", () => FinancialSwapValuation.Price(swap, market, new(ExactDecimal.Parse("100"), quote.Quantity), discounting, selected));
            Rejects.Code("side_payment_due", () => FinancialSwapValuation.CreateDiscounting(swap, due, selected));
        }
        Rejects.Code("side_payment_due", () => new CurrencyDefaultDiscounting(instrument.Sides.Select(m => m.Side.GenerateSchedule()), due, false, null));
        // A later side's missing discount curve cannot hide another side's due payment.
        var later = new FixedSide(Guid.NewGuid(), ((FlatPrice)fixedSide.Price).Price, unit, contract.DeliveryFrom, contract.DeliveryTo,
            At("2021-03-18T12:00:00Z"), FixedSide.Implementation, quote,SyntheticSideCalendars.Dated(false));
        Rejects.Code("side_payment_due", () => new CurrencyDefaultDiscounting([later.GenerateDatedSchedule(), floating.GenerateDatedSchedule()], due, true, null));
    }

    [Fact(DisplayName = "independent side rates: reusable payment inputs retain the supplied frozen context and each side's payment date")]
    public void ReusablePaymentInputsRetainTheFrozenContext()
    {
        var frozen=snapshot with { Selections=snapshot.Selections.SetItem(0,snapshot.Selections[0] with {
            Input=snapshot.Selections[0].Input with { Use=InputUse.FrozenFact } }) };
        var laterFixed=new FixedSide(Guid.NewGuid(),((FlatPrice)fixedSide.Price).Price,unit,contract.DeliveryFrom,
            contract.DeliveryTo,At("2021-03-18T12:00:00Z"),FixedSide.Implementation,quote,SyntheticSideCalendars.Dated(false));
        var separate=new FinancialSwapInstrument(Guid.NewGuid(),[new(laterFixed,ExactDecimal.Parse("-1")),
            new(floating,ExactDecimal.Parse("1"))],FinancialSwapInstrument.Implementation,true);
        var factors=FinancialSwapValuation.CreateDiscounting(separate,frozen,mapping);
        Assert.False(!ReferenceEquals(factors.Snapshot,frozen)||factors.Inputs.Count!=2||
            factors.Resolve(laterFixed.GenerateDatedSchedule(),frozen).Single().DiscountFactor.ToString()!="0.953002610966057441"||
            factors.Resolve(floating.GenerateDatedSchedule(),frozen).Single().DiscountFactor.ToString()!="0.971118981067694871",
            "Reusable discounting replaced the exact frozen context or shared independent payment factors");
        Rejects.Code("discount_context",()=>factors.Resolve(floating.GenerateDatedSchedule(),snapshot));
        var undiscounted=new FinancialSwapInstrument(Guid.NewGuid(),instrument.Sides,FinancialSwapInstrument.Implementation,false);
        var explicitInputs=FinancialSwapValuation.CreateDiscounting(undiscounted,frozen with { Selections=[frozen.Selections[0]] },null);
        Assert.False(explicitInputs.Inputs.Values.Any(p=>p.Enabled||p.Factor!=ExactDecimal.Parse("1")), "An explicitly undiscounted instrument required a rate default");
        Rejects.Code("discount_curve_missing",()=>FinancialSwapValuation.CreateDiscounting(separate,frozen,null));
    }

    [Fact(DisplayName = "independent side rates: invalid trade quantities fail before a discount mapping or side valuation is consumed")]
    public void InvalidTradeQuantitiesFailFirst()
    {
        var market = model.Build(snapshot, instrument.Dependencies, cancellation: TestContext.Current.CancellationToken);
        Rejects.Code("swap_quantity", () => FinancialSwapValuation.Price(instrument, market, new(default, quote.Quantity), true, null));
        Rejects.Code("swap_quantity", () => FinancialSwapValuation.Price(instrument, market, new(ExactDecimal.Parse("1"), R("wrong")), true, null));
    }

    [Fact(DisplayName = "independent side rates: shared sides retain each instrument's explicit discounting in the common risk portfolio")]
    public void SharedSidesRetainEachInstrumentsDiscounting()
    {
        var plain=new FinancialSwapInstrument(Guid.NewGuid(),instrument.Sides,FinancialSwapInstrument.Implementation,false);
        var book=Guid.NewGuid();
        RiskPosition Holding(FinancialSwapInstrument i)=>new(Guid.NewGuid(),Guid.NewGuid(),book,i.Id,
            new(ExactDecimal.Parse("100"),quote.Quantity),new(new Money(default,quote.Currency),quote.Quantity),new(default,quote.Currency));
        var setup=new ValuationSetup(ValuationMeasure.PresentValue,ImmutableDictionary<Guid,FuturesMarketBinding>.Empty,null)
        {InstrumentDiscounting=ImmutableDictionary<Guid,ISideDiscounting>.Empty
            .Add(instrument.Id,FinancialSwapValuation.CreateDiscounting(instrument,snapshot,mapping))
            .Add(plain.Id,FinancialSwapValuation.CreateDiscounting(plain,snapshot,null))};
        var portfolio=new ValuationPortfolio([instrument,plain],[Holding(instrument),Holding(plain)],setup);
        var bump=new QuoteBump(new(commodity.Key,InputUse.Variable),quote.Key,PriceUnit.FromQuote(quote),ExactDecimal.Parse("0.01"),QuoteBump.Convention);
        var risk=RiskEngine.Calculate(model,snapshot,portfolio,[bump],RiskEngine.NumericalPolicy,detail:RiskDetail.Books, cancellation: TestContext.Current.CancellationToken);
        var total=risk.Factors.Single().Totals.Single();
        Assert.False(total.Base.Amount.ToString()!="19.71118981067694871"||total.UpPnl.Amount.ToString()!="1.971118981067694871"||
            total.Delta.Value.ToString()!="197.1118981067694871"||total.Gamma.Value!=default,
            "Instrument-specific discounting was replaced by another instrument sharing its sides.");
        Rejects.Code("side_context",()=>RiskEngine.Calculate(model,snapshot,
            new ValuationPortfolio([instrument,plain],portfolio.Positions,setup with{InstrumentDiscounting=setup.InstrumentDiscounting.Remove(plain.Id)}),
            [bump],RiskEngine.NumericalPolicy));
        Rejects.Code("side_context",()=>new ValuationPortfolio([instrument,plain],portfolio.Positions,
            setup with{Discounting=FinancialSwapValuation.CreateDiscounting(instrument,snapshot,mapping)}));
    }

    [Fact(DisplayName = "independent side rates: side discount contexts require schedules and a selected snapshot")]
    public void SideDiscountContextsRequireSchedulesAndASnapshot()
    {
        Rejects.Code("discount_context", () => new CurrencyDefaultDiscounting(Array.Empty<SideSchedule>(), snapshot, false, null));
        Rejects.Code("discount_context", () => new CurrencyDefaultDiscounting([fixedSide.GenerateDatedSchedule()], null!, false, null));
    }

    [Fact(DisplayName = "independent side rates: par fixed price uses the independent floating PV and fixed payment discount factor")]
    public void ParFixedPriceUsesTheFloatingPvAndFixedPaymentFactor()
    {
        var early = new FixedSide(Guid.NewGuid(), new UnitPrice(ExactDecimal.Parse("0"), quote), unit,
            contract.DeliveryFrom, contract.DeliveryTo, At("2021-03-18T12:00:00Z"), FixedSide.Implementation, quote,SyntheticSideCalendars.Dated(false));
        var swap = new FinancialSwapInstrument(Guid.NewGuid(), [new(early, ExactDecimal.Parse("-1")),new(floating, ExactDecimal.Parse("1"))], FinancialSwapInstrument.Implementation, true);
        var par = FinancialSwapValuation.ParRate(swap,model.Build(snapshot,swap.Dependencies, cancellation: TestContext.Current.CancellationToken),mapping,new AmountFormat(12,CashTieRule.ToEven,false,true));
        // Independent oracle: 3.1 * floating DF / fixed DF, rounded at the selected boundary.
        Assert.False(par.Price.Value.ToString() != "3.158930318416", "Incorrect discounted par rate: "+par.Price.Value);
        var sameDate = FinancialSwapValuation.ParRate(instrument,model.Build(snapshot,instrument.Dependencies, cancellation: TestContext.Current.CancellationToken),mapping,new AmountFormat(12,CashTieRule.ToEven,false,true));
        Assert.False(sameDate.Price.Value.ToString()!="3.1", "Common payment DF did not cancel exactly");
    }

    [Fact(DisplayName = "independent side rates: two floating sides value independently with opposite membership directions")]
    public void TwoFloatingSidesValueIndependently()
    {
        var later = new FloatingSide(Guid.NewGuid(),PriceSettlementSelection.CurveTarget(R("index")),quote,unit,contract.DeliveryFrom,contract.DeliveryTo,
            [fixing],At("2021-03-18T12:00:00Z"),FloatingAveraging.MonthlyIndexPrice,
            [new(new(curve.Key,contract.Key),contract)],FloatingSide.IndexedImplementation,SyntheticSideCalendars.Dated(true),spread:new UnitPrice(ExactDecimal.Parse("0.2"),quote));
        var swap = new FinancialSwapInstrument(Guid.NewGuid(),[new(later,ExactDecimal.Parse("-1")),new(floating,ExactDecimal.Parse("1"))],FinancialSwapInstrument.Implementation,true);
        var result = FinancialSwapValuation.Evaluate(swap,model.Build(snapshot,swap.Dependencies, cancellation: TestContext.Current.CancellationToken),true,mapping);
        Assert.False(result.Instrument.PresentValue != value.Sides[1].Contribution.Value.PresentValue.Subtract(later.PV(new SideValuationContext(model.Build(snapshot,swap.Dependencies, cancellation: TestContext.Current.CancellationToken),new CurrencyDefaultDiscounting([later.GenerateDatedSchedule()],snapshot,true,mapping))).PresentValue), "Floating sides were netted before discounting");
        Rejects.Code("swap_par_rate",()=>FinancialSwapValuation.ParRate(swap,model.Build(snapshot,swap.Dependencies),mapping,new AmountFormat(6,CashTieRule.ToEven,false,true)));
    }

    [Fact(DisplayName = "independent side rates: identical reusable floating sides retain both memberships and offset exactly")]
    public void IdenticalFloatingSidesRetainBothMembershipsAndOffset()
    {
        var swap=new FinancialSwapInstrument(Guid.NewGuid(),[new(floating,ExactDecimal.Parse("-1")),new(floating,ExactDecimal.Parse("1"))],FinancialSwapInstrument.Implementation,true);
        var result=FinancialSwapValuation.Evaluate(swap,model.Build(snapshot,swap.Dependencies, cancellation: TestContext.Current.CancellationToken),true,mapping);
        Assert.False(result.Sides.Length!=2||result.Instrument.PresentValue.ToMoney().Amount!=default, "Opposing memberships were lost");
        var conflicting=new FloatingSide(floating.Id,PriceSettlementSelection.CurveTarget(R("index")),quote,unit,contract.DeliveryFrom,contract.DeliveryTo,[fixing],payment,FloatingAveraging.MonthlyIndexPrice,[new(new(curve.Key,contract.Key),contract)],FloatingSide.IndexedImplementation,SyntheticSideCalendars.Dated(true),spread:new UnitPrice(ExactDecimal.Parse("0.1"),quote));
        var invalid=new FinancialSwapInstrument(Guid.NewGuid(),[new(conflicting,ExactDecimal.Parse("-1")),new(floating,ExactDecimal.Parse("1"))],FinancialSwapInstrument.Implementation,true);
        Rejects.Code("side_definition",()=>FinancialSwapValuation.Evaluate(invalid,model.Build(snapshot,invalid.Dependencies),true,mapping));
    }

    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture).ToUniversalTime();
    private sealed class VisibleConnectedCurves : ICurveBindingResolver
    {
        public CurveKey Resolve(LogicalCurveKey curve, ResolvedCalculationContext context) => throw new MarketDataException("curve_binding", "The synthetic test uses exact versions.");
        public void RequireVisible(CurveKey curve, ResolvedCalculationContext context) { }
    }
}
