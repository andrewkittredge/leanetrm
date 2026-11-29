using System.Collections.Immutable;
using System.Numerics;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

// A Side's totals are the exact sums of the values its rows show, read across every page. Amounts and quantities are totalled for each
// row kind, and only where every row of that kind states one in one unit; present value is totalled over every row. Anything else is no
// total, with the reason.
internal static class ScheduleTotalsChecks
{
    static readonly ReferenceRevision Reference=new(Guid.NewGuid(),Guid.NewGuid());
    static readonly ReferenceKey Usd=new(Reference,"synthetic_usd"),Eur=new(Reference,"synthetic_eur"),Mwh=new(Reference,"synthetic_mwh"),Mw=new(Reference,"synthetic_mw");
    static readonly DateTimeOffset At=new(2041,3,1,0,0,0,TimeSpan.Zero);

    sealed class Rows(ImmutableArray<ScheduleInspectionRow> rows):SideScheduleSnapshot(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),"synthetic-manifest",At,At)
    {
        internal int Reads;
        public override ScheduleInspectionPage Read(int offset,int limit,CancellationToken ct=default)
        {
            SideScheduleInspection.RequirePage(offset,limit);Reads++;
            return new(SideId.ToString(),Manifest,ValuationAt,KnownAt,offset,rows.Length,[..rows.Skip(offset).Take(limit)]);
        }
        public override ScheduleCalculationPage Calculation(string contribution,int offset,int limit,CancellationToken ct=default)=>throw new NotSupportedException();
    }
    static ScheduleInspectionRow Row(int n,string kind,string? quantity,ReferenceKey? unit,string? amount,ReferenceKey? currency,string? pv)=>
        new($"row-{n}","output_guard",kind,null,null,At,At.AddHours(1),null,null,At,quantity,"1",amount,"1",pv,null,[],new("Scheduled",null,null,null,"Discounted",null))
        {QuantitySpecification=unit,Currency=currency};
    static SignedRatio Ratio(string text)
    {
        if(SignedRatio.TryParse(text,out var value))return value;
        var parts=text.Split('/');return new(BigInteger.Parse(parts[0]),BigInteger.Parse(parts[1]));
    }
    static void Require(bool condition,string message){if(!condition)throw new Exception(message);}

    internal static void Run()
    {
        // 130 delivery hours of 1.5 MWh at a third of a dollar each, then two cash payments: more than one 128-row page.
        var rows=Enumerable.Range(0,130).Select(n=>Row(n,"Delivery","1.5",Mwh,"1/3",Usd,"-0.25"))
            .Concat([Row(130,"Payment","2",Mwh,"10",Usd,"9.5"),Row(131,"Payment","3",Mwh,"-4",Usd,"-3.75")]).ToImmutableArray();
        var side=new Rows(rows);var totals=side.Totals();
        Require(side.Reads==2,"Totals read every page of the Side, 128 rows at a time.");
        Require(totals.Rows==132&&totals.Kinds.Select(k=>k.Kind).SequenceEqual(["Delivery","Payment"]),"Totals count every row and keep each row kind apart, in the order the rows show them.");
        var delivery=totals.Kinds[0];var payment=totals.Kinds[1];
        Require(delivery.Rows==130&&Ratio(delivery.Quantity!)==new SignedRatio(195,1)&&delivery.QuantitySpecification==Mwh&&
            Ratio(delivery.Amount!)==new SignedRatio(130,3)&&delivery.Currency==Usd,"A kind totals its rows' quantities and amounts exactly.");
        Require(payment.Rows==2&&Ratio(payment.Quantity!)==new SignedRatio(5,1)&&Ratio(payment.Amount!)==new SignedRatio(6,1),"Each kind is totalled on its own.");
        Require(Ratio(totals.PresentValue!)==new SignedRatio(-65,2)+new SignedRatio(23,4)&&totals.Currency==Usd&&totals.PresentValueReason is null,
            "Present value totals over every row of the Side.");

        // A unit or currency that differs, or a value a row does not state, leaves that total out and says why.
        var mixed=new Rows([Row(0,"Delivery","1",Mwh,"1",Usd,"1"),Row(1,"Delivery","1",Mw,"1",Eur,null)]).Totals();
        var kind=mixed.Kinds.Single();
        Require(kind.Quantity is null&&kind.QuantitySpecification is null&&kind.QuantityReason=="mixed_units","Quantities in different units have no total.");
        Require(kind.Amount is null&&kind.Currency is null&&kind.AmountReason=="mixed_currencies","Amounts in different currencies have no total.");
        Require(mixed.PresentValue is null&&mixed.PresentValueReason=="missing_values","A row without present value leaves the Side's present value untotalled.");
        var missing=new Rows([Row(0,"Delivery",null,null,null,null,"2"),Row(1,"Delivery","1",Mwh,"1",Usd,"3")]).Totals();
        Require(missing.Kinds[0].QuantityReason=="missing_values"&&missing.Kinds[0].AmountReason=="missing_values"&&missing.PresentValueReason=="missing_values",
            "A row without a quantity or amount has no total; present value whose currency a row does not state cannot be totalled either.");
        var empty=new Rows([]).Totals();
        Require(empty.Rows==0&&empty.Kinds.IsEmpty&&empty.PresentValue is null&&empty.PresentValueReason=="no_rows","A Side without rows has no totals.");
        Console.WriteLine("PASS Side schedule totals: exact sums across pages, by row kind, refusing mixed units, currencies and missing values");
    }
}
