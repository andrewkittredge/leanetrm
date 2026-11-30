using System.Collections.Immutable;
using OpenEtrm.Api;
using OpenEtrm.Api.Presentation;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Temporal;

internal static class RetainedSideCompositionChecks
{
    internal static void Run()
    {
        ImmutableArray<System.Text.Json.JsonElement> nativeGas=[
            ReferenceJson.PreserveNumericLexemes("""{"slot":0,"code":"delivery","role":"physical","direction":-1,"ratio_n":1,"ratio_d":1}"""),
            ReferenceJson.PreserveNumericLexemes("""{"slot":"1","code":"consideration","role":"consideration","direction":"1","ratio_n":"7","ratio_d":"9"}""")];
        if(RetainedInstrumentSidePresentation.GasComponent(nativeGas,0).Text("code")!="delivery"||
            RetainedInstrumentSidePresentation.GasComponent(nativeGas,1).Text("ratio_n")!="7")
            throw new Exception("The saved gas Side adapter must match exact ordered components through the native numeric-text row reader.");
        foreach(var malformed in new[]{nativeGas.RemoveAt(0),nativeGas.Add(nativeGas[0])})
        {
            try{RetainedInstrumentSidePresentation.GasComponent(malformed,0);}
            catch(MarketDataException error)when(error.Code=="instrument_side_presentation"){continue;}
            throw new Exception("A missing or repeated native component slot cannot acquire a saved Side.");
        }
        var f=StructuredPowerChecks.Fixture();var one=ExactDecimal.Parse("1");var day=new DateOnly(2040,2,1);
        var at=new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue,DateTimeKind.Utc));
        var interval=new DeliveryInterval(at,at.AddHours(1),day,0,0,1);var quote=f.Data.QuoteRows("energy_price").Single();
        var unit=new Quantity(one,new(f.Data.ReferenceRevision,"right"));
        var payment=new PaymentRule(PaymentFrequency.Monthly,PaymentDateRule.DaysAfterPeriodEnd,18,null,PaymentDayBasis.CalendarDays,null,DateRoll.Unadjusted,null,PaymentRule.Implementation);
        var calendars=new SideCalendarPolicy(CalendarBinding.NotApplicable(),CalendarBinding.NotApplicable(),CalendarBinding.NotApplicable(),SideCalendarPolicy.Implementation);
        OperatingSideTerms Terms(CurveRequest? curve)=>new(unit,quote,payment,ComponentKind.Payment,
            [new(interval,day,day.AddMonths(1),new(null,new(ExactDecimal.Parse("5"),quote.Quantity)),curve)],OperatingSideTerms.SupportedImplementation,calendars);
        var missing=new CurveRequest(new(f.Data.DefinitionRevision,"synthetic_missing_source"),new(f.Data.DefinitionRevision,Guid.NewGuid()));
        Side[] sides=[new FixedSide(Guid.NewGuid(),Terms(null),new FlatPrice(new(ExactDecimal.Parse("100"),quote))),new FloatingSide(Guid.NewGuid(),Terms(missing))];
        var programs=sides.Select((side,slot)=>{
            var program=BookedSideProgram.Compile(ScheduleDefinitionCompiler.Generate(side));
            return new RetainedSideProgram(slot,side.Id,Guid.NewGuid(),program.Identity,program);
        }).ToImmutableArray();
        ImmutableArray<InstrumentSideLabels> labels=[new(0,"Receipt","Contractual receipt","Company receives",[new("Terms",[new("Price","100")])]),
            new(1,"Consideration","Contractual consideration","Company pays",[new("Terms",[new("Price source","Exact retained market contract")])])];
        ImmutableArray<RetainedInstrumentSidePresentation.Membership> memberships=[new(0,ExactDecimal.Parse("1")),new(1,ExactDecimal.Parse("-1"),new(7,9))];
        var binding=Guid.NewGuid();var group=RetainedInstrumentSidePresentation.Compose(binding,unit.Specification,quote.Currency,programs,memberships,labels,"Retained contract composition");
        if(group.InstrumentId!=binding||group.BindingId!=binding||group.Sides.Length!=2||
            !group.Sides.Select(side=>side.SideId).SequenceEqual(programs.Select(program=>program.SideId))||
            group.Sides[1].RoleLabel!="Contractual consideration")
            throw new Exception("An unpriced retained view must expose every exact native program Side and binding without evaluating its missing market source.");
        var native=group.Sides[1].OverviewSections.Single(section=>section.Label=="Native membership");
        if(native.Values.Single(value=>value.Label=="Coefficient").Value!="-1"||native.Values.Single(value=>value.Label=="Quantity ratio").Value!="7 / 9")
            throw new Exception("A retained membership must preserve its exact signed coefficient and rational quantity ratio without manufacturing positive unit membership.");
        var request=System.Text.Json.JsonSerializer.SerializeToElement(new{profile="fixed_certified_cargo_cash_v1",conversionCode=(string?)null,direction="receive",considerationDirection="pay",
            certifiedCash=new{billableStage="discharge",quantityPolicy="full_cargo_certified_energy_v1",duePolicy="explicit_due_instant_v1",correctionDuePolicy="explicit_per_determination_v1",
                roundingPolicy="currency_minor_units_to_even_v1",titleClause="discharge",riskClause="load",fees=new[]{new{role="freight",stage="discharge",basis="fixed_per_cargo",amount="20000",direction="receive",paymentAt="2040-03-01T00:00:00Z",calendarPolicy=(object?)null}}}});
        var lngHead=System.Text.Json.JsonSerializer.SerializeToElement(new{instrument_id=binding,energy_quantity="49000",direction="1",cash_direction="-1",request});
        var lngPhysical=System.Text.Json.JsonSerializer.SerializeToElement(new{reference_catalog_id=unit.Specification.Revision.CatalogId,reference_revision_id=unit.Specification.Revision.RevisionId,
            quantity_code=unit.Specification.Code,currency_code=quote.Currency.Code});
        var lngGroup=RetainedInstrumentSidePresentation.Lng(new(lngHead,default,lngPhysical),programs.Add(programs[0] with{Slot=2}));
        var freight=lngGroup.Sides[2].OverviewSections.Single(s=>s.Label=="Native membership");
        if(lngGroup.Sides.Length!=3||freight.Values.Single(v=>v.Label=="Coefficient").Value!="1"||freight.Values.Single(v=>v.Label=="Quantity ratio").Value!="1 / 49000")
            throw new Exception("Saved LNG fee metadata must preserve its independent direction and exact per-cargo normalization.");
        var reused=programs.SetItem(1,programs[0] with{Slot=1});
        var repeated=RetainedInstrumentSidePresentation.Compose(binding,unit.Specification,quote.Currency,reused,memberships,labels,"Reused cash definition");
        if(repeated.Sides.Length!=2||repeated.Sides[0].SideId!=repeated.Sides[1].SideId||repeated.Sides[0].Slot==repeated.Sides[1].Slot)
            throw new Exception("One reusable Side identity can occur more than once with independent ordered membership roles and signs.");
        foreach(var malformed in new[]{programs.RemoveAt(0),programs.SetItem(1,programs[1] with{Slot=0}),
            programs.SetItem(1,programs[1] with{Identity=programs[0].Identity})})
        {
            try{RetainedInstrumentSidePresentation.Compose(binding,unit.Specification,quote.Currency,malformed,memberships,labels,"Retained");}
            catch(MarketDataException error)when(error.Code=="instrument_side_presentation"){continue;}
            throw new Exception("Missing, reordered or falsely attested retained program memberships cannot acquire a complete composition summary.");
        }
    }
}
