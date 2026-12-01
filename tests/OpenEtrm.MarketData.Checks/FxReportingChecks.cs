using System.Numerics;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

internal static class FxReportingChecks
{
    internal static void Run()
    {
        var reference=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey Currency(string code)=>new(reference,code);
        var eur=Currency("eur");var usd=Currency("usd");
        static ExactDecimal D(string text)=>ExactDecimal.Parse(text);
        var f=FxMath.Forward(D("1.1"),D("1"),D("1"),D("0.98"),D("0.95"),FxMath.ZeroBasis);
        if(f!=new SignedRatio(539,475))throw new Exception("Same-day EUR/USD forward parity failed.");
        var deferred=FxMath.Forward(D("1.1"),D("0.99"),D("0.98"),D("0.9"),D("0.8"),FxMath.ZeroBasis);
        var immediate=FxMath.Forward(D("1.1"),D("0.99"),D("0.98"),D("1"),D("1"),FxMath.ZeroBasis);
        if(deferred!=new SignedRatio(49,40)||immediate!=new SignedRatio(49,45))throw new Exception("Spot settlement normalization failed.");
        var carry=FxMath.Forward(D("1.1"),D("0.998"),D("0.996"),D("0.999"),D("0.997"),FxMath.ZeroBasis);
        Equal(FxReportingNumerics.Translate(ExactMoney.Parse("100",eur),usd,carry,FxReportingNumerics.Policy),"109.999778895805653433");
        foreach(var (native,expected) in new[]{("1/2000000000000000000","0"),("3/2000000000000000000","0.000000000000000002"),("-3/2000000000000000000","-0.000000000000000002")})
            Equal(FxReportingNumerics.Translate(ExactMoney.Parse(native,eur),usd,new(1,1),FxReportingNumerics.Policy),expected);
        // Different denominators do not become one portfolio-sized rational.
        var leaves=Enumerable.Range(1,300).Select(n=>FxReportingNumerics.Translate(ExactMoney.Parse($"1000000/{1000000+n}",eur),usd,carry,FxReportingNumerics.Policy)).ToArray();
        var total=FxReportingNumerics.Sum(leaves,usd,FxReportingNumerics.Policy);
        if(total!=FxReportingNumerics.Sum(leaves.Reverse(),usd,FxReportingNumerics.Policy))throw new Exception("Row order changed translated totals.");
        var limit=(BigInteger.One<<4096)-1;
        var huge=ExactMoney.Parse("0.000000000000000001",usd).Scale(new ExactRatio(limit,1));
        Reject("fx_numeric_range",()=>FxReportingNumerics.Sum([huge,huge.Scale(D("-1"))],usd,FxReportingNumerics.Policy));
        Reject("fx_numeric_policy",()=>FxReportingNumerics.Translate(ExactMoney.Parse("1",eur),usd,carry,""));
        Reject("fx_basis_policy",()=>FxMath.Forward(D("1"),D("1"),D("1"),D("1"),D("1"),"market"));
        Reject("fx_factor",()=>FxMath.Forward(D("1"),D("0"),D("1"),D("1"),D("1"),FxMath.ZeroBasis));
        CalendarDefinition Calendar(string code,params DateOnly[] closed)=>new(Currency(code),new(2026,11,1),new(2026,12,1),96,
            [..closed.Select(d=>new CalendarException(d,false))],CalendarDefinition.Implementation);
        var trade=new DateOnly(2026,11,20);
        DateOnly Spot(int lag,CalendarDefinition local,CalendarDefinition dollar)=>new FxSpotSettlement(lag,local,dollar,FxSpotSettlement.Policy).ValueDate(trade);
        if(Spot(2,Calendar("eur_days"),Calendar("usd_days",new DateOnly(2026,11,23)))!=new DateOnly(2026,11,24)||
            Spot(2,Calendar("eur_days"),Calendar("usd_days",new DateOnly(2026,11,24)))!=new DateOnly(2026,11,25)||
            Spot(2,Calendar("eur_days",new DateOnly(2026,11,23)),Calendar("usd_days"))!=new DateOnly(2026,11,25)||
            Spot(1,Calendar("cad_days"),Calendar("usd_days"))!=new DateOnly(2026,11,23)||
            Spot(1,Calendar("cad_days"),Calendar("usd_days",new DateOnly(2026,11,23)))!=new DateOnly(2026,11,24))
            throw new Exception("Pair settlement calendars confused intervening and value-date holidays.");
        Console.WriteLine("PASS FX numerical and settlement contracts: parity, deferred spot, carried cash, signed ties, bounded exact aggregation and pair-specific holiday dates.");
    }
    private static void Equal(ExactMoney value,string expected)
    {if(value.ToExactString()!=expected)throw new Exception($"Expected {expected}, got {value.ToExactString()}.");}
    private static void Reject(string code,Action action)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Expected "+code);}
}
