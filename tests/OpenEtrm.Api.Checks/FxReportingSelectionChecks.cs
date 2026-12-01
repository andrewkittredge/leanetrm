using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Fx;

internal static class FxReportingSelectionChecks
{
    internal static void Run()
    {
        var refs=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey C(string code)=>new(refs,code);
        var leg=new FxReportingLegSelection(Guid.NewGuid(),"eur_usd","synthetic_fx",1,false);
        var selection=new FxReportingSelection(C("usd"),FxReportingNumerics.Policy,FxReportingSelection.CurrentPv,[new(C("eur"),[leg])]);
        selection.Require();
        void Refuse(FxReportingSelection input)
        {
            try{input.Require();}catch(MarketDataException e)when(e.Code=="fx_reporting_selection"){return;}
            throw new Exception("An ambiguous or unsupported reporting selection was accepted.");
        }
        Refuse(selection with{ValuePolicy="undiscounted_as_spot"});
        Refuse(selection with{Paths=[new(C("eur"),[leg]),new(C("eur"),[leg])]});
        Refuse(selection with{Paths=[new(C("usd"),[leg])]});
        Refuse(selection with{Paths=[new(C("eur"),[])]});
        Refuse(selection with{Paths=[new(C("eur"),[leg,leg,leg])]});
        Refuse(selection with{Paths=[new(new(new(refs.CatalogId,Guid.NewGuid()),"eur"),[leg])]});
        Console.WriteLine("PASS explicit FX reporting selection: exact-reference currency, distinct ordered paths, versioned numerical/current-PV contracts.");
    }
}
