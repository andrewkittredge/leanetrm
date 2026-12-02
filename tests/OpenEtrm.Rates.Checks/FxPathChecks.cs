using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;
using OpenEtrm.Rates;
using OpenEtrm.Shared.Numerics;

internal static class FxPathChecks
{
    internal static int Run()
    {
        var refs=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());ReferenceKey R(string code)=>new(refs,code);
        var at=DateTimeOffset.Parse("2031-01-01T00:00:00Z");var known=at.AddDays(3);
        var eurUsd=FxPnlFixture.Curve(R("eur"),R("usd"),at,known,"2","0","0.365",2);
        var usdGbp=FxPnlFixture.Curve(R("usd"),R("gbp"),at,known,"3","0.365","0",1);
        var direct=FxReportingRate.FromQuote(eurUsd.At(at),false,known);
        var inverse=FxReportingRate.FromQuote(eurUsd.At(at),true,known);
        if(FxReportingNumerics.Multiply(direct.Factor,inverse.Factor)!=new SignedRatio(1,1))throw new Exception("Exact inverse FX factor failed.");
        var cross=direct.Then(FxReportingRate.FromQuote(usdGbp.At(at),false,known));
        // Normalize each different spot date first. Rounded native DFs are
        // 0.998003992015968064 (two days) and 0.999000999000999001 (one day).
        if(cross.Factor!=new SignedRatio(5988023952095808384,999000999000999001)||cross.Legs.Length!=2||cross.Source!=R("eur")||cross.Target!=R("gbp"))
            throw new Exception("Triangulation multiplied raw spots or lost its ordered primitive legs.");
        Reject(()=>direct.Then(inverse));
        Reject(()=>direct.Then(FxReportingRate.FromQuote(usdGbp.At(at.AddHours(1)),false,known)));
        Reject(()=>direct.Then(FxReportingRate.FromQuote(usdGbp.At(at),false,known.AddHours(1))));
        var sameCode=R("usd") with{Revision=new(refs.CatalogId,Guid.NewGuid())};
        Reject(()=>direct.Then(FxPnlFixture.Rate(sameCode,R("gbp") with{Revision=sameCode.Revision},at,known,"3")));
        Console.WriteLine("PASS FX routes: exact inversion, common-date triangulation with different spot lags, retained directions and no code-based currency remapping.");
        return 1;
    }
    private static void Reject(Action action)
    {try{action();}catch(MarketDataException e)when(e.Code=="fx_path"){return;}throw new Exception("Expected fx_path");}
}
