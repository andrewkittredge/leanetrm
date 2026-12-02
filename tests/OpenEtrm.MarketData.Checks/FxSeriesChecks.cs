using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;

internal static class FxSeriesChecks
{
    internal static void Run()
    {
        var revision=new DefinitionRevision(Guid.NewGuid(),Guid.NewGuid());var reference=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string code)=>new(reference,code);
        var series=new SeriesKey(revision,Guid.NewGuid());var pair=new FxPairDefinition(new(revision,"eur_usd"),R("eur"),R("usd"),series,R("synthetic"),FxMath.ZeroBasis);
        CurveModel Model(bool declared)=>new(revision,reference,[],[],[],[],[],
            [new(R("ratio"),NumericKind.Dimensionless,null,null,ExactDecimal.Parse("0.000001"),ExactDecimal.Parse("1000"))],
            [new(series,null,null,R("ratio"))],fxPairs:declared?[pair]:[]);
        var at=DateTimeOffset.Parse("2026-11-20T16:00:00Z");
        var observation=new MarketObservation(new(revision.CatalogId,Guid.NewGuid()),series,R("synthetic"),ObservationRole.IndexFixing,PublicationState.Final,at,ExactDecimal.Parse("1.1"));
        var snapshot=new MarketSnapshot(Guid.NewGuid(),revision,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,
            [new(new(series,InputUse.FrozenFact),observation)]);
        _=Model(true).Build(snapshot,[]);
        Refused(()=>Model(false).Build(snapshot,[]),"series_type");
        Refused(()=>Model(true).Build(snapshot with{Selections=[new(new(series,InputUse.Variable),observation)]},[]),"index_fixing_use");
        Refused(()=>Model(true).Build(snapshot with{Selections=[new(new(series,InputUse.Variable),observation with{Role=ObservationRole.Parameter})]},[]),"fx_spot_series");
        Console.WriteLine("PASS declared FX ratio series admit only their exact final frozen fixing; ordinary numeric parameters retain their contract.");
    }
    private static void Refused(Action action,string code)
    {try{action();}catch(MarketDataException e)when(e.Code==code){return;}throw new Exception("Expected "+code);}
}
