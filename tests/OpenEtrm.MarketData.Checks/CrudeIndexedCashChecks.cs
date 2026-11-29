using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Crude;
using OpenEtrm.MarketData.Physical;

internal static class CrudeIndexedCashChecks
{
    static readonly ReferenceRevision Revision=new(Guid.Parse("00000000-0000-4000-8000-000000000711"),Guid.Parse("00000000-0000-4000-8000-000000000712"));
    static ReferenceKey R(string code)=>new(Revision,code);
    static ExactDecimal D(string value)=>ExactDecimal.Parse(value);
    static readonly DateTimeOffset At=new(2041,6,10,12,0,0,TimeSpan.Zero);
    static readonly PriceUnit Unit=new(R("usd"),R("standard_bbl_60f"),D("1"));
    static Quantity Q(string value)=>new(D(value),Unit.Quantity);
    static ExactUnitPrice Price(string value)=>ExactUnitPrice.Parse(value,Unit);
    static CrudeIndexedCashTerms Terms(string quantity="1000",string provisional="75")=>new(Guid.NewGuid(),Guid.NewGuid(),1,Q(quantity),Unit,D("-1"),2,
        Price(provisional),At.AddDays(10),At.AddDays(20));
    static CrudeIndexedReceipt Receipt(string quantity)=>new(Guid.NewGuid(),1,Q(quantity),At);
    static CrudeIndexedDetermination Determine(CrudeIndexedCashTerms terms,CrudeIndexedReceipt receipt,CrudeDeterminationStage stage,
        string price,ImmutableArray<CrudeIndexedDetermination> history,Guid? evidence=null,DateTimeOffset? due=null)=>
        CrudeIndexedCash.Determine(terms,receipt,stage,Price(price),evidence??Guid.NewGuid(),history,Guid.NewGuid(),At.AddDays(history.Length+1),
            due??(stage==CrudeDeterminationStage.Provisional?terms.ProvisionalDueAt:terms.FinalDueAt));
    static void Equal(Money actual,string expected)
    {if(actual.Currency!=Unit.Currency||actual.Amount!=D(expected))throw new Exception($"Expected {expected} USD, got {actual.Amount}.");}
    static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException error)when(error.Code==code){return;}throw new Exception($"Expected {code}.");}

    public static void Run()
    {
        var physical=new CrudeReceiptTerms(Guid.NewGuid(),Guid.NewGuid(),new(R("facility"),R("custody")),R("grade"),Q("1000"),new(At.AddDays(-1),At.AddDays(1)));
        var receipts=ImmutableArray.Create(new CrudeAcceptedReceipt(Guid.NewGuid(),At,Q("400"),physical.Grade,physical.Location,CrudeReceiptTitle.Transferred),
            new CrudeAcceptedReceipt(Guid.NewGuid(),At,Q("600"),physical.Grade,physical.Location,CrudeReceiptTitle.Transferred));
        var quantity=CrudeReceiptQuantities.Assess(physical,receipts,At);
        if(quantity.Accepted.Amount!=D("1000")||quantity.Remaining.Amount!=default)throw new Exception("Partial receipts conserve the independently booked physical total.");
        var deliveryRevision=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey Delivery(string code)=>new(deliveryRevision,code);
        var deliveryQuantity=new QuantitySpecification(Delivery("certified_volume"),Delivery("synthetic_crude"),Delivery("standard_60f"),Delivery("barrel"),Delivery("volume"));
        var pricingQuantity=new QuantitySpecification(Unit.Quantity,R("synthetic_crude"),R("standard_60f"),R("barrel"),R("volume"));
        UnitConverter Units(QuantitySpecification q)=>new([new(q.Unit,q.Dimension,"bbl")],[],[q]);
        var equivalence=new CrudeQuantityEquivalence(deliveryQuantity,pricingQuantity,[0,3,0,0,0,0,0],[0,3,0,0,0,0,0],
            CrudeQuantityEquivalence.Policy,Units(deliveryQuantity),Units(pricingQuantity));
        var mapped=physical with{Grade=Delivery("certified_grade"),Location=new(Delivery("facility"),Delivery("custody")),QuantityEquivalence=equivalence};
        var mappedReceipts=receipts.Select(r=>r with{Grade=mapped.Grade,Location=mapped.Location}).ToImmutableArray();
        var mappedState=CrudeReceiptQuantities.Assess(mapped,mappedReceipts,At);
        if(mappedState.Accepted.Amount!=D("1000"))throw new Exception("Declared standard-volume equivalence preserves receipt conservation across exact reference revisions.");
        Reject("crude_receipt_terms",()=>CrudeReceiptQuantities.Assess(mapped with{QuantityEquivalence=null},mappedReceipts,At));
        Reject("crude_receipt_terms",()=>CrudeReceiptQuantities.Assess(mapped with{ContractQuantity=new(D("1000"),R("another_quantity"))},mappedReceipts,At));
        var delivery=new CrudeOwnedReceiptDeliveryBehavior().Assess(new(physical,receipts,At));
        if(delivery.Activities.Length!=2||delivery.Activities.Any(a=>a.Geometry is not DeliveryTransferGeometry)||delivery.Measures.Single(m=>m.Code=="owned").Value!="1000")throw new Exception("Owned receipt inspection preserves discrete transfer geometry independently of cash pricing.");
        var feeTerms=new CrudeReceiptFeeTerms(Q("1000"),new(new(D("0.005"),Unit),D("1")),At.AddDays(20),new(CrudeReceiptCash.RoundingImplementation,2,CashTieRule.ToEven));
        var feeInvoice=new CrudeCashInvoice(Guid.NewGuid(),CrudeCashComponent.HandlingFee,receipts[0].Id,1,null,At);
        var feeState=CrudeReceiptFeeCash.Reconcile(feeTerms,receipts,[feeInvoice],[],At);
        Equal(feeState.Invoices[0].Amount,"2");Equal(feeState.Cash.Uninvoiced,"3");
        Reject("crude_invoice_component",()=>CrudeReceiptFeeCash.Reconcile(feeTerms,receipts,[feeInvoice with{Component=CrudeCashComponent.Consideration}],[],At));
        Reject("crude_receipt_reference",()=>CrudeReceiptQuantities.Assess(physical,receipts.SetItem(0,receipts[0] with{Grade=R("different_grade")}),At));
        Reject("crude_receipt_title",()=>CrudeReceiptQuantities.Assess(physical,receipts.SetItem(0,receipts[0] with{Title=CrudeReceiptTitle.NotTransferred}),At));
        Reject("crude_receipt_quantity",()=>CrudeReceiptQuantities.Assess(physical,receipts.SetItem(0,receipts[0] with{Quantity=Q("401")}),At));
        var terms=Terms();var receipt=Receipt("1000");
        var provisional=Determine(terms,receipt,CrudeDeterminationStage.Provisional,"75",[]);
        var final=Determine(terms,receipt,CrudeDeterminationStage.Final,"76",[provisional]);
        Equal(provisional.Contribution,"-75000");Equal(final.Contribution,"-1000");Equal(final.RoundedTotal,"-76000");
        Reject("crude_indexed_due_date",()=>Determine(terms,receipt,CrudeDeterminationStage.Final,"76",[provisional],due:At.AddDays(50)));
        Reject("crude_indexed_due_date",()=>CrudeIndexedCash.Determine(terms,receipt,CrudeDeterminationStage.Final,Price("76"),Guid.NewGuid(),
            [provisional],Guid.NewGuid(),terms.FinalDueAt.AddHours(5),terms.FinalDueAt.AddDays(1)));
        var correction=Determine(terms,receipt,CrudeDeterminationStage.Final,"74",[provisional,final],Guid.NewGuid(),At.AddDays(35));
        Equal(correction.Contribution,"2000");Equal(correction.RoundedTotal,"-74000");
        if(final.PreviousReceiptId!=provisional.Id||correction.PreviousReceiptId!=final.Id||correction.PreviousTotalId!=final.Id||correction.DueAt!=At.AddDays(35))
            throw new Exception("A correction retains its receipt and cumulative predecessors and its explicit due date.");
        Reject("crude_indexed_stage",()=>Determine(terms,receipt,CrudeDeterminationStage.Provisional,"75",[provisional,final]));
        Reject("crude_indexed_coverage",()=>Determine(terms,receipt with{Quantity=Q("999")},CrudeDeterminationStage.Final,"74",[provisional,final]));
        Reject("crude_indexed_history",()=>Determine(terms,receipt,CrudeDeterminationStage.Final,"74",[provisional,final with{Contribution=new(D("-999"),Unit.Currency)}]));
        Console.WriteLine("PASS indexed crude: provisional, final and corrected entitlements retain exact receipt coverage and immutable contributions");

        var first=Receipt("400");var second=Receipt("600");
        var a=Determine(terms,first,CrudeDeterminationStage.Provisional,"75",[]);
        var b=Determine(terms,second,CrudeDeterminationStage.Provisional,"75",[a]);
        var c=Determine(terms,first,CrudeDeterminationStage.Final,"76",[a,b]);
        var d=Determine(terms,second,CrudeDeterminationStage.Final,"76",[a,b,c]);
        Equal(a.Contribution,"-30000");Equal(b.Contribution,"-45000");Equal(c.Contribution,"-400");Equal(c.RoundedTotal,"-75400");Equal(d.Contribution,"-600");Equal(d.RoundedTotal,"-76000");
        var reversed=Determine(terms,second,CrudeDeterminationStage.Final,"76",[a,b]);
        var other=Determine(terms,first,CrudeDeterminationStage.Final,"76",[a,b,reversed]);
        Equal(other.RoundedTotal,"-76000");
        Reject("crude_indexed_coverage",()=>Determine(terms,Receipt("1"),CrudeDeterminationStage.Provisional,"75",[a,b]));
        var cents=Terms("2","0.005");
        var cent1=Determine(cents,Receipt("1"),CrudeDeterminationStage.Provisional,"0.005",[]);
        var cent2=Determine(cents,Receipt("1"),CrudeDeterminationStage.Provisional,"0.005",[cent1]);
        Equal(cent1.Contribution,"0");Equal(cent2.Contribution,"-0.01");
        var rational=Determine(Terms("3"),Receipt("3"),CrudeDeterminationStage.Final,"221/3",[]);
        Equal(rational.Contribution,"-221");
        Console.WriteLine("PASS indexed crude: mixed receipt stages, independent correction order, coverage capacity and cumulative exact rounding");

        foreach(var (price,adjustment) in new[]{("0","2"),("-1","3")})
        {
            var signed=Terms("1","2");var one=Receipt("1");
            var original=Determine(signed,one,CrudeDeterminationStage.Provisional,"2",[]);
            var changed=Determine(signed,one,CrudeDeterminationStage.Final,price,[original]);
            Equal(changed.Contribution,adjustment);
        }
        Console.WriteLine("PASS indexed crude: zero and negative final prices produce independently signed credit contributions");
        Cash();
    }

    static void Cash()
    {
        var terms=Terms();var receipt=Receipt("1000");
        var provisional=Determine(terms,receipt,CrudeDeterminationStage.Provisional,"75",[]);
        var final=Determine(terms,receipt,CrudeDeterminationStage.Final,"76",[provisional]);
        var original=new CrudeIndexedDocument(Guid.NewGuid(),1,At.AddDays(1),[provisional.Id],[]);
        var paid=new CrudeIndexedPayment(Guid.NewGuid(),2,At.AddDays(2),provisional.Id,new(D("-60000"),Unit.Currency));
        var adjustment=new CrudeIndexedDocument(Guid.NewGuid(),3,At.AddDays(3),[final.Id],[original.Id]);
        var state=CrudeIndexedCash.Reconcile(terms,[provisional,final],[original,paid,adjustment],At.AddDays(4));
        Equal(state.Payable,"-16000");Equal(state.Receivable,"0");Equal(state.Paid,"-60000");
        var bankPayment=new CrudeIndexedAllocatedPayment(Guid.NewGuid(),4,At.AddDays(4),new(D("-16000"),Unit.Currency),
            [new(provisional.Id,new(D("-15000"),Unit.Currency)),new(final.Id,new(D("-1000"),Unit.Currency))]);
        var onePayment=CrudeIndexedCash.Reconcile(terms,[provisional,final],[original,paid,adjustment,bankPayment],At.AddDays(4));
        Equal(onePayment.Payable,"0");Equal(onePayment.Receivable,"0");Equal(onePayment.Paid,"-76000");
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional,final],
            [original,paid,adjustment,bankPayment with{Amount=new(D("-15999.99"),Unit.Currency)}],At.AddDays(4)));
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional,final],
            [original,paid,adjustment,bankPayment with{Allocations=[bankPayment.Allocations[0],bankPayment.Allocations[0]]}],At.AddDays(4)));
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional,final],
            [original,paid,adjustment,bankPayment with{Allocations=[new(Guid.NewGuid(),new(D("-16000"),Unit.Currency))]}],At.AddDays(4)));
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional,final],
            [original,paid,adjustment,bankPayment with{Allocations=[new(provisional.Id,new(D("-16000"),Unit.Currency))]}],At.AddDays(4)));
        Console.WriteLine("PASS indexed crude: one external payment conserves explicit same-currency obligation allocations");
        var finish=new CrudeIndexedPayment(Guid.NewGuid(),4,At.AddDays(4),provisional.Id,new(D("-15000"),Unit.Currency));
        var finishAdjustment=new CrudeIndexedPayment(Guid.NewGuid(),5,At.AddDays(4),final.Id,new(D("-1000"),Unit.Currency));
        state=CrudeIndexedCash.Reconcile(terms,[provisional,final],[original,paid,adjustment,finish,finishAdjustment],At.AddDays(4));
        Equal(state.Payable,"0");Equal(state.Paid,"-76000");
        var correction=Determine(terms,receipt,CrudeDeterminationStage.Final,"74",[provisional,final],Guid.NewGuid(),At.AddDays(35));
        var credit=new CrudeIndexedDocument(Guid.NewGuid(),6,At.AddDays(5),[correction.Id],[adjustment.Id]);
        state=CrudeIndexedCash.Reconcile(terms,[provisional,final,correction],[original,paid,adjustment,finish,finishAdjustment,credit],At.AddDays(6));
        Equal(state.Receivable,"2000");Equal(state.Paid,"-76000");
        var refund=new CrudeIndexedPayment(Guid.NewGuid(),7,At.AddDays(6),correction.Id,new(D("2000"),Unit.Currency));
        state=CrudeIndexedCash.Reconcile(terms,[provisional,final,correction],[original,paid,adjustment,finish,finishAdjustment,credit,refund],At.AddDays(6));
        Equal(state.Receivable,"0");Equal(state.Paid,"-74000");
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional],[original,paid,finish with{Ordinal=3,Amount=new(D("-15000.01"),Unit.Currency)}],At.AddDays(6)));
        Reject("crude_indexed_document",()=>CrudeIndexedCash.Reconcile(terms,[provisional,final],[original,paid,adjustment with{Adjusts=[]}],At.AddDays(6)));
        Reject("crude_indexed_document",()=>CrudeIndexedCash.Reconcile(terms,[provisional],[original,original with{Id=Guid.NewGuid(),Ordinal=2}],At.AddDays(6)));
        Reject("crude_indexed_payment",()=>CrudeIndexedCash.Reconcile(terms,[provisional],[paid with{Ordinal=1}],At.AddDays(6)));
        Console.WriteLine("PASS indexed crude: documents preserve determinations; partial payments, adjustments and refunds retain gross allocations");

        var lower=Determine(terms,receipt,CrudeDeterminationStage.Final,"74",[provisional]);
        var lowerNote=new CrudeIndexedDocument(Guid.NewGuid(),3,At.AddDays(3),[lower.Id],[original.Id]);
        var pay14=new CrudeIndexedPayment(Guid.NewGuid(),4,At.AddDays(4),provisional.Id,new(D("-14000"),Unit.Currency));
        state=CrudeIndexedCash.Reconcile(terms,[provisional,lower],[original,paid,lowerNote,pay14],At.AddDays(6));
        Equal(state.Payable,"-1000");Equal(state.Receivable,"1000");Equal(state.Paid,"-74000");
        if(state.Balances.Any(b=>b.Open.Amount==default))throw new Exception("Net zero cannot settle two opposing obligations.");
        var apply=new CrudeIndexedCreditApplication(Guid.NewGuid(),5,At.AddDays(5),provisional.Id,lower.Id,new(D("1000"),Unit.Currency));
        state=CrudeIndexedCash.Reconcile(terms,[provisional,lower],[original,paid,lowerNote,pay14,apply],At.AddDays(6));
        Equal(state.Payable,"0");Equal(state.Receivable,"0");Equal(state.Paid,"-74000");
        Reject("crude_indexed_credit",()=>CrudeIndexedCash.Reconcile(terms,[provisional,lower],[original,paid,lowerNote,pay14,apply with{Amount=new(D("1000.01"),Unit.Currency)}],At.AddDays(6)));
        Reject("crude_indexed_credit",()=>CrudeIndexedCash.Reconcile(terms,[provisional,lower],[original,paid,lowerNote,pay14,apply with{PayableId=lower.Id,ReceivableId=provisional.Id}],At.AddDays(6)));
        Reject("crude_indexed_history",()=>CrudeIndexedCash.Reconcile(terms,[provisional,lower with{Terms=terms with{TradeId=Guid.NewGuid()}}],[original,paid,lowerNote],At.AddDays(6)));
        Reject("crude_indexed_time",()=>CrudeIndexedCash.Reconcile(terms,[provisional,lower],[original,paid,lowerNote,pay14,apply],At.AddDays(4)));
        Console.WriteLine("PASS indexed crude: credit application is explicit, scoped, bounded and independent of external cash");
    }
}
