using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Calculation;
using OpenEtrm.MarketData.Gas;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

// Synthetic December 2031 gas-day sides. The daily side is a hand-built
// delivery program whose quantities and prices are explicit source inputs; the
// monthly cash sides are compiled from real fixed-price payment terms.
internal static class ScheduleViewChecks
{
    private static readonly ReferenceRevision Reference=new(Guid.NewGuid(),Guid.NewGuid());
    private static readonly DefinitionRevision Definitions=new(Guid.NewGuid(),Guid.NewGuid());
    private static ReferenceKey R(string code)=>new(Reference,code);
    private static readonly DateTimeOffset From=new(2031,12,1,0,0,0,TimeSpan.Zero);
    private static readonly DateTimeOffset PayAt=new(2032,1,26,0,0,0,TimeSpan.Zero);
    private static readonly QuoteSpecification Quote=new(R("synthetic_quote"),QuoteKind.Outright,R("synthetic_usd"),R("synthetic_mmbtu"),
        ExactDecimal.Parse("1"),ExactDecimal.Parse("0.001"),ExactDecimal.Parse("0.001"),ExactDecimal.Parse("-1000"),ExactDecimal.Parse("1000"));
    private static readonly QuoteSpecification EuroQuote=Quote with{Key=R("synthetic_eur_quote"),Currency=R("synthetic_eur")};
    private static readonly ImmutableArray<string> Levels=["month","day"];
    private static readonly Func<DateOnly,DateTimeOffset> Utc=day=>new(day.ToDateTime(TimeOnly.MinValue),TimeSpan.Zero);
    private static readonly ImmutableArray<(string,ScheduleViewMeasure)> Columns=
        [("quantity",ScheduleViewMeasure.Quantity),("price",ScheduleViewMeasure.Price),("amount",ScheduleViewMeasure.Amount)];
    private static ExactDecimal D(string text)=>ExactDecimal.Parse(text);
    private static ScheduleNumber N(string text)=>ScheduleNumber.Parse(text);
    private static SignedRatio S(int numerator,int denominator=1)=>new(numerator,denominator);

    internal static void Run()
    {
        var before=From.AddDays(-1);
        var daily=Daily(31,before,_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed));
        var view=ScheduleViews.Build([daily],Levels,Utc);
        var month=Row(view,"2031-12");var days=view.Rows.Where(row=>row.Level=="day").ToArray();
        Equal(month.Cells["physical.quantity"].Value,"310000");
        if(days.Length!=31||days[0].Key!="2031-12-01"||days[0].OperatingDate!="2031-12-01"||days.Any(day=>day.Parent!="2031-12")||
            month.Parent is not null||month.Start!=From||month.End!=From.AddDays(31)||days[18].Start!=From.AddDays(18)||view.Rows[0]!=month)
            throw new Exception("Daily quantities sum exactly to the month and leaf rows are keyed by operating date.");
        Pass("daily quantities sum exactly to the month");

        // A binding that governs part of its instrument shows only its own gas days, and every total is theirs.
        var kept=ScheduleViews.Build([daily],Levels,Utc,coverage:new(new(2031,12,1),new(2031,12,11)));
        var keptMonth=Row(kept,"2031-12");var keptDays=kept.Rows.Where(row=>row.Level=="day").ToArray();
        Equal(keptMonth.Cells["physical.quantity"].Value,"100000");Equal(kept.Totals["physical.quantity"].Value,"100000");
        if(keptDays.Length!=10||keptDays[^1].Key!="2031-12-10"||keptMonth.End!=From.AddDays(10)||kept.Leaves!=10)
            throw new Exception("A binding's schedule holds its own days only.");
        var successor=ScheduleViews.Build([daily],Levels,Utc,coverage:new(new(2031,12,11),DateOnly.MaxValue));
        if(Row(successor,"2031-12").Cells["physical.quantity"].Value!="210000"||Row(successor,"2031-12").Start!=From.AddDays(10)||
            successor.Rows.Count(row=>row.Level=="day")!=21)throw new Exception("The successor's schedule starts on its effective day.");
        // A payment whose window lies wholly inside the coverage is shown; one across its edge is not split for display.
        var monthCash=Cash("cash","3.412",1,before);
        Equal(Row(ScheduleViews.Build([daily,monthCash],Levels,Utc,coverage:new(new(2031,12,1),new(2032,1,1))),"2031-12").Cells["cash.amount"].Value,"1057720");
        Reject("schedule_view",()=>ScheduleViews.Build([daily,monthCash],Levels,Utc,coverage:new(new(2031,12,1),new(2031,12,11))));
        Pass("a binding's schedule shows its own days and totals, and refuses a payment across its edge");

        var cash=Cash("cash","3.412",1,before);var fee=Cash("fee","0.045",-1,before);
        var inspected=SideScheduleInspection.Read(cash,Utc,0,48);
        if(inspected.Total!=1||inspected.Rows is not [var payment]||payment.DeliveryFrom!=new DateOnly(2031,12,1)||
            payment.DeliveryTo!=new DateOnly(2032,1,1)||payment.ValueAt!=PayAt||payment.Quantity!="310000"||payment.Price!="3.412"||
            payment.Amount!="1057720"||payment.DiscountFactor!="1"||payment.PresentValue!="1057720"||payment.Lifecycle.Due!="NotDue"||
            payment.Lifecycle.Cash!="NotTracked"||payment.QuantitySpecification!=Quote.Quantity||payment.Currency!=Quote.Currency||payment.QuoteMultiplier!="1"||payment.PriceUnit!=PriceUnit.FromQuote(Quote))throw new Exception("The shared inspector must expose exact schedule dates and evaluated price, discount, value and independent lifecycle facts.");
        if(payment.PaymentTiming!="utc_payment_day")throw new Exception("Retained cash inspection must retain its actual saved UTC payment-day law.");
        var signed=SideScheduleInspection.Read(cash with{Coefficient=S(-1),Scale=D("2")},Utc,0,48).Rows.Single();
        if(signed.Quantity!="-620000"||signed.Amount!="-2115440"||signed.PresentValue!="-2115440"||signed.Price!="3.412"||signed.DiscountFactor!="1")
            throw new Exception("Inspection applies the signed membership and trade scale only to quantities and money.");
        var fractional=SideScheduleInspection.Read(cash with{Coefficient=S(-2,3),Scale=D("2")},Utc,0,1).Rows.Single();
        if(fractional.Quantity!="-1240000/3"||fractional.Amount!="-4230880/3"||fractional.PresentValue!=fractional.Amount||fractional.Price!="3.412")
            throw new Exception("Signed non-unit memberships retain exact rational quantities and values.");
        var paged=SideScheduleInspection.Read(daily,Utc,15,4);
        if(paged.Total!=31||paged.Rows.Length!=4||paged.Rows[0].Start!=From.AddDays(15)||paged.Rows[0].End!=From.AddDays(16)||paged.Rows[0].Lifecycle.Cash is not null||paged.Rows[0].DeliveryFrom is not null||paged.Rows[0].OperatingDate!=new DateOnly(2031,12,16))
            throw new Exception("Inspection pages native physical intervals without inventing cash state.");
        if(paged.Rows.Any(row=>row.PaymentTiming is not null))throw new Exception("Physical inspection must not invent cash timing.");
        Pass("shared schedule inspection keeps dates, exact values, scale, paging and lifecycle axes");
        var calculation=SideScheduleInspection.Calculation(cash with{Coefficient=S(-1),Scale=D("2")},Utc,inspected.Rows[0].Key,0,128);
        if(calculation.ValueBasis!="unit_side_v1"||calculation.TradeQuantityScale!="2"||calculation.MembershipNumerator!="-1"||calculation.MembershipDenominator!="1"||
            !calculation.Rows.Any(r=>r.Operation=="amount"&&r.Value=="1057720")||!calculation.Rows.Any(r=>r.Operation=="discount"&&r.Value=="1")||
            !calculation.Rows.Any(r=>r.Operation=="weighted_price")||calculation.Rows.Select(r=>r.Key).Distinct().Count()!=calculation.Total||
            calculation.Rows.SelectMany(r=>r.Inputs).Any(i=>!calculation.Rows.Any(r=>r.Key==i.Key)))
            throw new Exception("Calculation drill-down follows exact native inputs and declares its unit-side values and holding scale.");
        if(calculation.Rows.Where(r=>r.ValueAt is not null).Any(r=>r.PaymentDate!=new DateOnly(2032,1,26))||
            SideScheduleInspection.Calculation(daily,Utc,paged.Rows[0].Key,0,128).Rows.Any(r=>r.PaymentDate is not null))
            throw new Exception("Calculation rows distinguish contractual cash dates from physical value instants.");
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Read(cash,Utc,0,129));
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Calculation(cash,Utc,"-1:0",0,48));
        Pass("calculation inspection exposes averaging and discount operands with an explicit value basis");
        var partialInspection=Daily(31,before,_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed),new(From.AddDays(10),From.AddDays(12)));
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Read(partialInspection,Utc,0,4));
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Calculation(partialInspection,Utc,"5:0",0,48));
        var wrongReceipt=new ScheduleSourceReceipt(Guid.NewGuid(),daily.Program.Identity,cash.Evaluation.Context,ImmutableDictionary<ScheduleSourceCell,ScheduleSourceEvidence>.Empty);
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Calculation(cash with{Evaluation=cash.Evaluation with{SourceReceipt=wrongReceipt}},Utc,inspected.Rows[0].Key,0,48));
        var wrongContext=wrongReceipt with{Program=cash.Program.Identity,Context=Context(before,before.AddHours(-1))};
        Reject("side_schedule_inspection",()=>SideScheduleInspection.Calculation(cash with{Evaluation=cash.Evaluation with{SourceReceipt=wrongContext}},Utc,inspected.Rows[0].Key,0,48));
        Pass("unevaluated contribution cells and foreign program evidence cannot become inspected financial rows");

        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        try{SideScheduleInspection.Read(cash,Utc,0,1,cancelled.Token);throw new Exception("Cancelled inspection returned a row.");}catch(OperationCanceledException){}
        try{SideScheduleInspection.Calculation(cash,Utc,inspected.Rows[0].Key,0,1,cancelled.Token);throw new Exception("Cancelled calculation returned evidence.");}catch(OperationCanceledException){}
        try{SideScheduleInspection.Plan("cash",cash.Program,Utc,before,before,0,1,"synthetic_refusal",cancelled.Token);throw new Exception("Cancelled plan returned a row.");}catch(OperationCanceledException){}
        var unavailable=SideScheduleInspection.Plan("cash",cash.Program,Utc,PayAt.AddDays(1),PayAt.AddDays(1),0,48,"side_payment_due").Rows.Single();
        if(unavailable.Lifecycle.Delivery!="Elapsed"||unavailable.Lifecycle.Due!="Due"||unavailable.Lifecycle.Cash!="NotTracked"||unavailable.PresentValue is not null||
            unavailable.Amount is not null||unavailable.Lifecycle.UnavailableReason!="side_payment_due")throw new Exception("An elapsed plan must not become paid or acquire a zero/substituted PV.");
        view=ScheduleViews.Build([daily,cash,fee],Levels,Utc);month=Row(view,"2031-12");
        if(view.Rows.Where(row=>row.Level=="day").Any(day=>day.Cells["cash.amount"].Value is not null||day.Cells["cash.price"].Value is not null||
            !day.Cells["cash.amount"].Sources.IsEmpty))
            throw new Exception("A monthly payment side is blank on day rows.");
        Equal(month.Cells["cash.amount"].Value,"1057720");Equal(month.Cells["cash.quantity"].Value,"310000");Equal(month.Cells["cash.price"].Value,"3.412");
        Pass("a monthly payment side is blank on day rows and set on the month row");

        var monthlyView=ScheduleViews.Build([daily,cash,fee],["term","month","day"],Utc);
        if(!monthlyView.Levels.SequenceEqual(Levels)||!monthlyView.Rows.Select(row=>(row.Key,row.Parent)).SequenceEqual(view.Rows.Select(row=>(row.Key,row.Parent))))
            throw new Exception("A one-month view retains its existing levels and row keys when a term row is unnecessary.");

        var termCash=Cash("payment","3",-1,before,days:62);
        var termView=ScheduleViews.Build([daily,termCash],
            ["term","month","day"],Utc);
        var term=Row(termView,"term");
        if(term.Start!=From||term.End!=From.AddDays(62)||term.Parent is not null||term.Level!="term"||termView.Leaves!=31||
            termView.Rows.Where(row=>row.Level=="month").Any(row=>row.Parent!="term")||
            termView.Rows.Where(row=>row.Level!="term").Any(row=>row.Cells["payment.amount"].Value is not null))
            throw new Exception("A whole-term scalar payment stays on its exact term without allocation to month or day rows.");
        Equal(term.Cells["physical.quantity"].Value,"310000");Equal(term.Cells["payment.amount"].Value,"-1860000");
        Equal(term.Cells["trade.net_cash"].Value,"-1860000");
        Equal(termView.Totals["payment.amount"].Value,"-1860000");
        Equal(term.Cells["trade.payment_at"].Value,From.AddDays(87).ToString("O",System.Globalization.CultureInfo.InvariantCulture));
        var overlapping=ScheduleViews.Build([daily,termCash,Cash("other","2",1,before,days:45)],["term","month","day"],Utc);
        Equal(Row(overlapping,"term").Cells["trade.net_cash"].Value,"-960000");
        Equal(overlapping.Totals["trade.net_cash"].Value,"-960000");
        Equal(Row(overlapping,"term").Cells["trade.payment_at"].Value,null);
        Equal(Row(overlapping,"term").Cells["other.quantity"].Value,"450000");
        if(Row(overlapping,"term").End!=From.AddDays(62)||overlapping.Rows.Where(row=>row.Level!="term").Any(row=>row.Cells["other.amount"].Value is not null))
            throw new Exception("Independent scalar spans retain their own values and payment dates under the aggregate term interval.");
        Reject("schedule_view",()=>ScheduleViews.Build([termCash],Levels,Utc));
        Pass("whole-term payments retain their interval and explicit payment date without monthly allocation");

        Equal(month.Cells["physical.price"].Value,"3.412");
        var uneven=Daily(31,before,_=>(N("10000"),VolumeState.Contractual),day=>(N(day==4?"3.413":"3.412"),SchedulePriceFacts.Fixed));
        var unevenView=ScheduleViews.Build([uneven],Levels,Utc);
        if(Row(unevenView,"2031-12").Cells["physical.price"].Value is not null||Row(unevenView,"2031-12-05").Cells["physical.price"].Value!="3.413")
            throw new Exception("A coarse price is set only when all children agree.");
        Pass("coarse price is set only when all children agree");

        Equal(month.Cells["physical.amount"].Value,"1057720");
        var third=Daily(1,before,_=>(new(1,3),VolumeState.Contractual),_=>(N("3"),SchedulePriceFacts.Fixed));
        var thirdDay=Row(ScheduleViews.Build([third],Levels,Utc),"2031-12-01");
        Equal(thirdDay.Cells["physical.amount"].Value,"1");Equal(thirdDay.Cells["physical.quantity"].Value,"1/3");
        var scaled=Row(ScheduleViews.Build([daily with{Scale=D("2"),Coefficient=S(-1)}],Levels,Utc),"2031-12");
        Equal(scaled.Cells["physical.quantity"].Value,"-620000");Equal(scaled.Cells["physical.amount"].Value,"-2115440");Equal(scaled.Cells["physical.price"].Value,"3.412");
        var share=Row(ScheduleViews.Build([daily with{Coefficient=S(50,51)}],Levels,Utc),"2031-12");
        Equal(share.Cells["physical.quantity"].Value,"15500000/51");Equal(share.Cells["physical.amount"].Value,"52886000/51");
        Pass("amounts keep exact decimals");

        Equal(month.Cells["trade.net_cash"].Value,"1043770");Equal(view.Totals["trade.net_cash"].Value,"1043770");
        Equal(month.Cells["trade.payment_at"].Value,PayAt.ToString("O",System.Globalization.CultureInfo.InvariantCulture));
        if(view.Rows.Where(row=>row.Level=="day").Any(day=>day.Cells["trade.net_cash"].Value is not null))
            throw new Exception("Net cash sits only on the rows where sides report payments.");
        Pass("net cash sums signed cash sides");

        var sourced=Daily(31,before,day=>(N("10000"),day==0?VolumeState.Metered:VolumeState.Contractual),
            _=>(N("3.412"),SchedulePriceFacts.Projected|SchedulePriceFacts.PublishedFixing));
        var sourcedView=ScheduleViews.Build([sourced],Levels,Utc);
        Sources(Row(sourcedView,"2031-12").Cells["physical.quantity"],"contract","meter");
        Sources(Row(sourcedView,"2031-12-01").Cells["physical.quantity"],"meter");
        Sources(Row(sourcedView,"2031-12-02").Cells["physical.price"],"fwd","fixed");
        Sources(Row(sourcedView,"2031-12").Cells["physical.amount"],"contract","meter","fwd","fixed");
        Pass("sources map and union upward");

        SideViewInput Recorded(DateOnly day,string source)=>daily with{Recorded=ImmutableDictionary<DateOnly,ScheduleViewQuantity>.Empty.Add(day,new(S(9000),source))};
        var recordedView=ScheduleViews.Build([Recorded(new(2031,12,5),"nominated")],Levels,Utc);
        var recorded=Row(recordedView,"2031-12-05");var recordedMonth=Row(recordedView,"2031-12");
        Equal(recorded.Cells["physical.quantity"].Value,"9000");Sources(recorded.Cells["physical.quantity"],"nominated");
        Equal(recorded.Cells["physical.amount"].Value,"34120");Sources(recorded.Cells["physical.amount"],"contract");
        Equal(Row(recordedView,"2031-12-04").Cells["physical.quantity"].Value,"10000");
        Equal(recordedMonth.Cells["physical.quantity"].Value,"309000");Sources(recordedMonth.Cells["physical.quantity"],"contract","nominated");
        Equal(recordedMonth.Cells["physical.amount"].Value,"1057720");
        // On a forward price, Contract on the recorded day's amount comes from the contract quantity it is evaluated on, not the price.
        var forward=Row(ScheduleViews.Build([Daily(31,before,_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Projected)) with
            {Recorded=ImmutableDictionary<DateOnly,ScheduleViewQuantity>.Empty.Add(new(2031,12,5),new(S(9000),"allocated"))}],Levels,Utc),"2031-12-05");
        Sources(forward.Cells["physical.amount"],"contract","fwd");Sources(forward.Cells["physical.quantity"],"allocated");Equal(forward.Cells["physical.amount"].Value,"34120");
        Reject("schedule_view",()=>ScheduleViews.Build([Recorded(new(2032,1,5),"nominated")],Levels,Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([Recorded(new(2031,12,5),"contract")],Levels,Utc));
        Pass("a recorded day quantity replaces only that day's shown quantity and keeps the contract amount");

        if(view.Delivered is not null||view.Remaining is not null||view.DeliveredLeaves!=0||view.Leaves!=31||view.Rows.Any(row=>row.Delivered))
            throw new Exception("Before the first day nothing is delivered.");
        var at=From.AddDays(19);
        var delivered=ScheduleViews.Build([Daily(31,at,_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed)),
            Cash("cash","3.412",1,at),Cash("fee","0.045",-1,at)],Levels,Utc);
        if(delivered.DeliveredLeaves!=19||delivered.Leaves!=31||delivered.Delivered is null||delivered.Remaining is null||delivered.ValuationAt!=at||delivered.ProgressBasis is not null||
            !Row(delivered,"2031-12-19").Delivered||Row(delivered,"2031-12-20").Delivered||Row(delivered,"2031-12").Delivered)
            throw new Exception("Rows ending by the valuation instant are delivered.");
        Equal(delivered.Delivered["physical.quantity"].Value,"190000");Equal(delivered.Remaining["physical.quantity"].Value,"120000");
        Equal(delivered.Delivered["physical.amount"].Value,"648280");Equal(delivered.Remaining["physical.amount"].Value,"409440");
        Equal(delivered.Delivered["cash.amount"].Value,null);Equal(delivered.Remaining["trade.net_cash"].Value,"1043770");
        foreach(var key in new[]{"physical.quantity","physical.amount"})
            if(D(delivered.Delivered[key].Value!)+D(delivered.Remaining[key].Value!)!=D(delivered.Totals[key].Value!))
                throw new Exception("Delivered plus remaining equals the totals.");
        Pass("rows ending by the valuation instant are delivered");

        // Demand reads a cell paid by the valuation instant in the base lane only; the view shows it from that lane.
        var paid=Daily(31,PayAt.AddDays(1),_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed));
        var baseOnly=paid with{Evaluation=paid.Evaluation with{Values=[..paid.Evaluation.Values.Select(lanes=>new ScheduleLaneColumns(lanes.Base,
            lanes.Scenario with{Presence=[..Enumerable.Repeat(ScheduleCellPresence.NotDemanded,lanes.Scenario.Presence.Length)]}))]}};
        foreach(var side in new[]{paid,baseOnly})
        {
            var shown=ScheduleViews.Build([side],Levels,Utc);
            Equal(Row(shown,"2031-12").Cells["physical.amount"].Value,"1057720");Equal(Row(shown,"2031-12-31").Cells["physical.quantity"].Value,"10000");
            if(shown.DeliveredLeaves!=31||!shown.Rows.All(row=>row.Delivered))throw new Exception("Every paid row is delivered.");
        }
        Pass("cells paid by the valuation instant show from the lane demand resolved");

        // An amount beyond the working decimal range is shown as its exact ratio.
        var large=Row(ScheduleViews.Build([Daily(1,before,_=>(new(System.Numerics.BigInteger.Pow(10,24),1),VolumeState.Contractual),_=>(N("1"),SchedulePriceFacts.Fixed))],Levels,Utc),"2031-12-01");
        Equal(large.Cells["physical.amount"].Value,"1000000000000000000000000/1");
        Pass("values beyond the working decimal range keep their exact ratio");

        var quantityRow=daily.Program.Document.Instructions.Single(instruction=>instruction.Output.Operation=="amount").Inputs["quantity"][0];
        var quantities=daily.Evaluation.Values[quantityRow];
        var shortQuantity=daily with{Evaluation=daily.Evaluation with{Values=daily.Evaluation.Values.SetItem(quantityRow,new(quantities.Base,
            quantities.Scenario with{Values=quantities.Scenario.Values[..2],States=quantities.Scenario.States[..2],Presence=quantities.Scenario.Presence[..2]}))}};
        Reject("schedule_view",()=>ScheduleViews.Build([shortQuantity],Levels,Utc));
        var partial=Daily(31,before,_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed),new(From,From.AddDays(10)));
        Reject("schedule_view",()=>ScheduleViews.Build([partial],Levels,Utc));
        // An ended cell left out by coverage, not by the whole-gas-day lifecycle, is unresolved like any other.
        var endedPartial=Daily(31,From.AddDays(20),_=>(N("10000"),VolumeState.Contractual),_=>(N("3.412"),SchedulePriceFacts.Fixed),new(From.AddDays(10),From.AddDays(31)));
        Reject("schedule_view",()=>ScheduleViews.Build([endedPartial],Levels,Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([daily,cash],Levels,day=>new(day.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(-5))));
        Reject("schedule_view",()=>ScheduleViews.Build([daily,cash,Cash("euro","3.412",1,before,EuroQuote)],Levels,Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([daily,Cash("cash","3.412",1,before,known:before.AddHours(-1))],Levels,Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([daily],["month"],Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([cash],["day"],Utc));
        Reject("schedule_view",()=>ScheduleViews.Build([daily,daily],Levels,Utc));
        Pass("missing cells, malformed operands, clock disagreement, mixed net-cash currencies, sides under different contexts and unsupported levels refuse");
        GasComposition();
    }

    // A compiled physical gas side on a 09:00 gas-day clock with compiled fixed
    // cash and fee sides over the same operating days.
    private static void GasComposition()
    {
        var f=new CommodityLookupFixture(2,monthly:true);
        var lookup=f.Swap(monthly:true,monthOrdinal:0).Floating.GenerateSchedule().Rows[0].Prices[0].Lookup!;
        var from=lookup.Contract.DeliveryFrom;var to=lookup.Contract.DeliveryTo;
        ReferenceKey G(string code)=>new(f.Quote.Key.Revision,code);
        var zone=TimeZoneInfo.CreateCustomTimeZone("synthetic_minus_six",TimeSpan.FromHours(-6),"synthetic_minus_six","synthetic_minus_six");
        var clock=GasDayClock.Capture(G("gas_clock"),zone,9*60);
        var location=new GasDeliveryLocation(G("pipeline"),G("zone"),G("delivery_point"));
        var assignment=new GasValuationAssignment(G("gas_value"),location,G("gas_product"),from,to,lookup.Settlement,lookup.Quote,
            new(lookup.Market,lookup.Contract),lookup.Fixing,new UnitPrice(default,f.Quote));
        PhysicalGasSide Physical(DateOnly start,DateOnly end)=>new(Guid.NewGuid(),location,G("gas_product"),
            new(clock,start,end,GasQuantityBasis.PerOperatingDay,new(D("1"),f.Quote.Quantity),GasFuelConvention.None,default),[assignment],SyntheticSideCalendars.Physical());
        FixedSide Fixed(string price)=>new(Guid.NewGuid(),new FlatPrice(new UnitPrice(D(price),f.Quote)),f.Quote,new(D("1"),f.Quote.Quantity),
            [new(from,to,clock.Boundary(to).AddDays(2),new(to.DayNumber-from.DayNumber,1),null)],SyntheticSideCalendars.FixedPeriods([new(from,to,clock.Boundary(to).AddDays(2),new(to.DayNumber-from.DayNumber,1),null)]));
        var before=clock.Boundary(from).AddDays(-1);
        SideViewInput Side(string code,Side side,int coefficient,DateTimeOffset? at=null,
            ScheduleLifecycleSelection lifecycle=ScheduleLifecycleSelection.FutureDelivery)
        {
            var program=Load(ScheduleDefinitionCompiler.Generate(side,lifecycle:lifecycle));var demand=program.Inputs(Context(at??before));
            var evaluation=program.Execute(demand,"base","base",Inputs(program,demand,(row,_)=>row.Operation=="price_lookup"?
                (N("3.412"),new(null,SchedulePriceFacts.Projected)):(N("1"),default)));
            return new(code,evaluation,program,D("10000"),S(coefficient),Columns);
        }
        ImmutableArray<SideViewInput> sides=[Side("physical",Physical(from,to),1),Side("cash",Fixed("3.412"),-1),Side("fee",Fixed("0.045"),-1)];
        var view=ScheduleViews.Build(sides,Levels,clock.Boundary);
        var month=Row(view,from.ToString("yyyy-MM",System.Globalization.CultureInfo.InvariantCulture));
        var days=view.Rows.Where(row=>row.Parent==month.Key).ToArray();
        if(to.DayNumber-from.DayNumber!=31||month.Start!=clock.Boundary(from)||month.End!=clock.Boundary(to)||month.Start.UtcDateTime.Hour!=15||
            days.Length!=31||days.Select((day,n)=>day.Start!=clock.Boundary(from.AddDays(n))||day.End!=clock.Boundary(from.AddDays(n+1))).Any(wrong=>wrong)||
            days.Any(day=>day.Cells["cash.amount"].Value is not null))
            throw new Exception("Gas-day rows and the cash month row must share the 09:00 operating-day boundary.");
        Equal(month.Cells["physical.quantity"].Value,"310000");Equal(month.Cells["physical.amount"].Value,"1057720");
        Equal(month.Cells["cash.amount"].Value,"-1057720");Equal(month.Cells["fee.amount"].Value,"-13950");
        Equal(month.Cells["trade.net_cash"].Value,"-1071670");Equal(days[0].Cells["physical.price"].Value,"3.412");
        Reject("schedule_view",()=>ScheduleViews.Build(sides,Levels,Utc));
        Pass("a 09:00 gas composition anchors days and its cash month on the gas-day boundary");

        var partialPhysical=Side("physical",Physical(from.AddDays(3),from.AddDays(20)),1);
        var capacity=GasChargeSides.Capacity(Guid.NewGuid(),new(D("0.02"),f.Quote),new(D("1"),f.Quote.Quantity),clock,
            from.AddDays(13),from.AddDays(25),2,SyntheticSideCalendars.Dated(false),f.Quote);
        var charge=Side("charge",capacity,-1) with{MonthlyScalarRows=true};
        ImmutableArray<SideViewInput> independent=[partialPhysical,charge];
        var chargeView=ScheduleViews.Build(independent,Levels,clock.Boundary,independentIntervals:true);
        Reject("schedule_view",()=>ScheduleViews.Build(independent,Levels,clock.Boundary));
        Reject("schedule_view",()=>ScheduleViews.Build(independent,Levels,Utc,independentIntervals:true));
        var chargeMonth=Row(chargeView,month.Key);
        if(chargeMonth.Start!=clock.Boundary(from.AddDays(3))||chargeMonth.End!=clock.Boundary(from.AddDays(25)))
            throw new Exception("The month spans both exact gas-day intervals.");
        foreach(var cells in new[]{chargeMonth.Cells,chargeView.Totals})
        {
            Equal(cells["physical.quantity"].Value,"170000");Equal(cells["physical.amount"].Value,"580040");
            Equal(cells["charge.quantity"].Value,"-120000");Equal(cells["charge.amount"].Value,"-2400");
            Equal(cells["trade.net_cash"].Value,"-2400");
        }
        var chargeDays=chargeView.Rows.Where(row=>row.Level=="day").ToArray();
        if(chargeDays.Length!=17||chargeDays.Any(row=>Columns.Any(column=>row.Cells["charge."+column.Item1].Value is not null)))
            throw new Exception("The partial capacity amount stays on its monthly row.");
        Pass("an independent gas charge keeps its exact monthly values beside a different partial physical term");

        SideViewInput Capacity(DateOnly start,DateOnly end,DateTimeOffset at) =>
            Side("capacity",GasChargeSides.Capacity(Guid.NewGuid(),new(D("0.02"),f.Quote),new(D("1"),f.Quote.Quantity),clock,
                start,end,2,SyntheticSideCalendars.Dated(false),f.Quote),-1,at,ScheduleLifecycleSelection.StartedPhysicalDelivery) with{MonthlyScalarRows=true};
        var day=to.AddDays(-1);
        var lump=Side("premium",GasChargeSides.LumpSum(Guid.NewGuid(),new(D("50"),f.Quote),new(D("1"),f.Quote.Quantity),clock,
            clock.Boundary(to).AddHours(9),SyntheticSideCalendars.Dated(false),f.Quote),-1) with{Scale=D("1")};
        var stub=ScheduleViews.Build([Side("physical",Physical(day,to),1),lump,Capacity(day,to.AddDays(2),before)],
            Levels,clock.Boundary,independentIntervals:true);
        var stubMonth=Row(stub,"2041-01");var nextMonth=Row(stub,"2041-02");var matchingDay=Row(stub,"2041-01-31");
        Equal(stubMonth.Cells["capacity.quantity"].Value,"-10000");Equal(stubMonth.Cells["capacity.price"].Value,"0.02");
        Equal(stubMonth.Cells["capacity.amount"].Value,"-200");Equal(nextMonth.Cells["capacity.amount"].Value,"-400");
        Equal(stub.Totals["capacity.quantity"].Value,"-30000");Equal(stub.Totals["capacity.amount"].Value,"-600");
        Equal(matchingDay.Cells["physical.amount"].Value,"34120");Equal(matchingDay.Cells["premium.amount"].Value,"-50");
        foreach(var column in Columns)Equal(matchingDay.Cells["capacity."+column.Item1].Value,null);
        Pass("a one-day capacity stub stays monthly beside a daily lump sum and physical day");

        var middle=clock.Boundary(from.AddDays(9));
        var earlyEnd=from.AddDays(4);var lateStart=from.AddDays(14);var lateEnd=from.AddDays(19);
        var chargeFirst=ScheduleViews.Build([Side("physical",Physical(lateStart,lateEnd),1,middle,ScheduleLifecycleSelection.StartedPhysicalDelivery),Capacity(from,earlyEnd,middle)],
            Levels,clock.Boundary,independentIntervals:true);
        if(chargeFirst.ProgressBasis!="native_schedule_rows_v1"||chargeFirst.DeliveredLeaves!=1||chargeFirst.Leaves!=6||chargeFirst.Delivered is null||chargeFirst.Remaining is null||Row(chargeFirst,"2041-01").Delivered)
            throw new Exception("One ended capacity row counts even while all five physical days are in the future.");
        Equal(chargeFirst.Delivered["trade.net_cash"].Value,"-800");Equal(chargeFirst.Delivered["capacity.quantity"].Value,"-40000");
        Equal(chargeFirst.Delivered["physical.quantity"].Value,null);Equal(chargeFirst.Remaining["physical.quantity"].Value,"50000");
        Equal(chargeFirst.Remaining["physical.amount"].Value,"170600");Equal(chargeFirst.Remaining["trade.net_cash"].Value,null);
        Pass("a completed monthly charge is delivered alongside five remaining physical days");

        var physicalFirst=ScheduleViews.Build([Side("physical",Physical(from,earlyEnd),1,middle,ScheduleLifecycleSelection.StartedPhysicalDelivery),Capacity(lateStart,lateEnd,middle)],
            Levels,clock.Boundary,independentIntervals:true);
        if(physicalFirst.ProgressBasis!="native_schedule_rows_v1"||physicalFirst.DeliveredLeaves!=4||physicalFirst.Leaves!=5||physicalFirst.Delivered is null||physicalFirst.Remaining is null||Row(physicalFirst,"2041-01").Delivered)
            throw new Exception("Four ended physical days cannot complete progress while the capacity row is in the future.");
        Equal(physicalFirst.Delivered["physical.quantity"].Value,"40000");Equal(physicalFirst.Delivered["physical.amount"].Value,null);
        Equal(physicalFirst.Delivered["trade.net_cash"].Value,null);
        Equal(physicalFirst.Remaining["physical.quantity"].Value,null);Equal(physicalFirst.Remaining["capacity.quantity"].Value,"-50000");
        Equal(physicalFirst.Remaining["trade.net_cash"].Value,"-1000");
        Pass("four completed physical days leave progress open for the remaining monthly charge");
    }

    private static SideViewInput Daily(int days,DateTimeOffset valuation,Func<int,(ScheduleNumber,VolumeState)> quantity,Func<int,(ScheduleNumber,SchedulePriceFacts)> price,
        DeliveryCoverage? coverage=null)
    {
        var program=Load(DailyDefinition(days));var demand=program.Inputs(Context(valuation),coverage:coverage);
        var evaluation=program.Execute(demand,"base","base",Inputs(program,demand,(row,cell)=>row.Operation switch
        {
            "quantity_input"=>(quantity(cell).Item1,new(quantity(cell).Item2,SchedulePriceFacts.None){Stage=QuantityStage.Delivered}),
            "price_lookup"=>(price(cell).Item1,new(null,price(cell).Item2)),
            _=>(N("1"),default)
        }));
        return new("physical",evaluation,program,D("1"),S(1),Columns);
    }
    private static SideViewInput Cash(string code,string price,int direction,DateTimeOffset valuation,QuoteSpecification? quote=null,DateTimeOffset? known=null,int days=31)
    {
        var q=quote??Quote;
        var side=new FixedSide(Guid.NewGuid(),new FlatPrice(new UnitPrice(D(price),q)),q,new(D("1"),q.Quantity),
            [new(DateOnly.FromDateTime(From.UtcDateTime),DateOnly.FromDateTime(From.AddDays(days).UtcDateTime),From.AddDays(days+25),new(days*10000,1),null)],SyntheticSideCalendars.FixedPeriods([new(DateOnly.FromDateTime(From.UtcDateTime),DateOnly.FromDateTime(From.AddDays(days).UtcDateTime),From.AddDays(days+25),new(days*10000,1),null)]));
        var program=Load(ScheduleDefinitionCompiler.Generate(side));var demand=program.Inputs(Context(valuation,known));
        var evaluation=program.Execute(demand,"base","base",Inputs(program,demand,(_,_)=>(N("1"),default)));
        return new(code,evaluation,program,D("1"),S(direction),Columns);
    }
    private static ScheduleDefinition DailyDefinition(int days)
    {
        ScheduleDefinitionRow Row(int ordinal,string key,string role,string operation,string kind,int? grid,ReferenceKey? unit,ReferenceKey? currency,string? quote,
            DateTimeOffset? at,int? payment,ImmutableSortedDictionary<string,string> parameters)=>
            new(ordinal,key,role,operation,1,kind,unit,currency,quote,null,null,null,null,null,at,payment,null,null,parameters){Grid=grid};
        var P=ScheduleProgramFixture.P;
        var rows=new[]{
            Row(0,"quantity","source","quantity_input","quantity",0,Quote.Quantity,null,null,null,null,P(("stage","Delivered"))),
            Row(1,"price","source","price_lookup","price",0,Quote.Quantity,Quote.Currency,"1",null,null,P(("selection","interval_attribute_lookup_v1"))),
            Row(2,"amount","contribution","amount","money",0,null,Quote.Currency,null,null,null,P()),
            Row(3,"discount","source","discount","factor",null,null,null,null,PayAt,0,P(("policy","context_required_v1"))),
            Row(4,"discounted","intermediate","pv","money",0,null,Quote.Currency,null,PayAt,0,P()),
            Row(5,"value","root","output_guard","money",0,null,Quote.Currency,null,PayAt,0,P(("measure","value_excluding_overdue_v1"),("lifecycle","interval_delivery_v1"),
                ("pricePolicy","selected_context_v1"),("averaging","none"),("firstFixingAt","none"),("paymentRule","synthetic_explicit_dates_v1"),("unadjustedPayment","none"))),
            Row(6,"total","intermediate","sum_cells","money",null,null,Quote.Currency,null,null,null,P()),
            Row(7,"side/pv","root","sum","money",null,null,Quote.Currency,null,null,null,P())};
        var first=DateOnly.FromDateTime(From.UtcDateTime).DayNumber;
        return new(Guid.NewGuid(),"synthetic_gas_days","synthetic_daily_delivery_v1","",ScheduleDefinition.CurrentSchema,ScheduleDefinition.CurrentGenerator,rows,
            [new(2,"quantity",0,0),new(2,"price",0,1),new(4,"amount",0,2),new(4,"discount",0,3),new(5,"amount",0,2),new(5,"discounted",0,4),new(6,"input",0,5),new(7,"input",0,6)],
            [new(0,"source","quantity_source",null,null,null,null,null,null,null,Definitions,"synthetic_meter"),
             new(1,"curve","curve_interval",null,null,null,null,null,null,null,Definitions,"synthetic_gas")],
            [new("pv",7,"pv")],[],
            [new(0,"gas_days",R("synthetic_utc_gas_day"),new(2031,12,1),0,From,TimeSpan.TicksPerDay,days,[..Enumerable.Range(0,days)],
                [..Enumerable.Repeat(1,days)],[..Enumerable.Range(first,days)],[..Enumerable.Repeat(0,days)],[..Enumerable.Repeat(1,days)])]);
    }
    private static BookedSideProgram Load(ScheduleDefinition definition)
    {
        var bytes=BookedSideProgram.Compile(definition).Write();
        return BookedSideProgram.Read(bytes,new(BookedSideProgram.Digest(bytes),definition.Manifest,definition.Family,definition.EconomicIdentity,definition.PricingBindingIdentity));
    }
    // Sides evaluated at one instant share one context; a different knowledge cutoff is another context.
    private static readonly Guid ContextId=Guid.NewGuid();
    private static ResolvedCalculationContext Context(DateTimeOffset at,DateTimeOffset? known=null)=>new(ContextId,"synthetic_schedule_view_v1",at,known??at,at,at);
    private static Dictionary<ScheduleInputAddress,ScheduleInputValue<ScheduleValueColumn>> Inputs(BookedSideProgram program,ScheduleInputDemandSet demand,
        Func<ScheduleDefinitionRow,int,(ScheduleNumber Number,ScheduleCellState State)> resolve)
    {
        var result=new Dictionary<ScheduleInputAddress,ScheduleInputValue<ScheduleValueColumn>>();
        foreach(var input in demand.Sources)
        {
            var row=program.Document.Instructions[input.Instruction].Output;
            var numbers=ImmutableArray.CreateBuilder<ScheduleNumber>();var states=ImmutableArray.CreateBuilder<ScheduleCellState>();var presence=ImmutableArray.CreateBuilder<ScheduleCellPresence>();
            for(var cell=0;cell<input.Uses.Length;cell++)
            {
                if(input.Uses[cell]==ScheduleInputLanes.None){numbers.Add(default);states.Add(default);presence.Add(ScheduleCellPresence.NotDemanded);continue;}
                var value=resolve(row,cell);numbers.Add(value.Number);states.Add(value.State);presence.Add(ScheduleCellPresence.Resolved);
            }
            result.Add(new(row.Ordinal,"base"),new(demand.Context,"base",new(row.OutputKind,row.Grid,row.Unit,row.Currency,row.QuoteMultiplier,
                numbers.ToImmutable(),states.ToImmutable(),presence.ToImmutable())));
        }
        return result;
    }
    private static ScheduleViewRow Row(ScheduleView view,string key)=>view.Rows.Single(row=>row.Key==key);
    private static void Equal(string? actual,string? expected)
    {if(actual!=expected)throw new Exception($"Expected exact view value {expected ?? "blank"}; received {actual ?? "blank"}.");}
    private static void Sources(ScheduleViewCell cell,params string[] expected)
    {if(!cell.Sources.SequenceEqual(expected))throw new Exception($"Expected sources [{string.Join(",",expected)}]; received [{string.Join(",",cell.Sources)}].");}
    private static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Expected structured refusal:"+code);}
    private static void Pass(string name)=>Console.WriteLine("PASS schedule view: "+name);
}
