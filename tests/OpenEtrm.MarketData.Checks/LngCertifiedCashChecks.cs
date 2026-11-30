using System.Collections.Immutable;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Lng;
using OpenEtrm.MarketData.Trading;

internal static class LngCertifiedCashChecks
{
    internal static void Run(Action<SidedInstrument,SideValuationContext>? inspect=null)
    {
        var revision=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string code)=>new(revision,code);
        ExactDecimal N(string value)=>ExactDecimal.Parse(value);
        var energy=new QuantitySpecification(R("gross_energy"),R("lng"),R("gross_energy"),R("mmbtu"),R("energy"));
        var mass=new QuantitySpecification(R("discharge_mass"),R("lng"),R("discharge_mass"),R("tonne"),R("mass"));
        var conversion=new LngMassEnergyConversion(R("synthetic_50"),mass,energy,N("50"),LngMassEnergyConversion.Policy);
        var at=new DateTimeOffset(2021,1,15,12,0,0,TimeSpan.Zero);
        LngCargoCertificate Certificate(string amount,int number,Guid? previous=null,LngCargoStage stage=LngCargoStage.Discharge,
            LngCertificateQuality quality=LngCertificateQuality.Conforming)=>new(Guid.NewGuid(),number,previous,stage,
                new(new(N(amount),stage==LngCargoStage.Load?energy.Key:mass.Key),energy,stage==LngCargoStage.Load?null:conversion),
                quality,at,at.AddDays(number),"Synthetic certificate "+number);
        var original=Certificate("980",1);var corrected=Certificate("982",2,original.Id);
        var load=Certificate("50000",1,stage:LngCargoStage.Load);
        LngCargoCash.ValidateCertificates([load,original,corrected]);
        Equal(corrected.Quantity.Energy.Amount.ToString(),"49100");
        var trade=Guid.NewGuid();var instrument=Guid.NewGuid();
        var cargo=new LngCertifiedCashComponent(trade,instrument,1,LngCargoStage.Discharge,LngCargoCashBasis.CertifiedEnergy,
            new(R("usd"),energy.Key,N("1")),N("10"),N("-1"),2,at.AddDays(30));
        LngCargoCashDetermination Determine(LngCertifiedCashComponent component,LngCargoCertificate cert,
            ImmutableArray<LngCargoCashDetermination> history)=>LngCargoCash.Determine(component,cert,history,Guid.NewGuid(),
                cert.EffectiveAt,history.IsEmpty?component.DueAt:at.AddDays(35));
        var first=Determine(cargo,original,[]);var next=Determine(cargo,corrected,[first]);
        Equal(first.RoundedTotal.Amount.ToString(),"-490000");Equal(next.RoundedTotal.Amount.ToString(),"-491000");
        Equal(next.Contribution.Amount.ToString(),"-1000");
        if(next.PreviousId!=first.Id||next.Certificate!=corrected)throw new Exception("A correction retains both predecessors.");
        var freight=cargo with{Slot=2,Basis=LngCargoCashBasis.FixedPerCargo,Rate=N("20000")};
        var f1=Determine(freight,original,[]);var f2=Determine(freight,corrected,[f1]);
        Equal(f1.RoundedTotal.Amount.ToString(),"-20000");Equal(f2.Contribution.Amount.ToString(),"0");
        var handling=cargo with{Slot=3,Rate=N("0.1")};
        var h1=Determine(handling,original,[]);var h2=Determine(handling,corrected,[h1]);
        Equal(h1.RoundedTotal.Amount.ToString(),"-4900");Equal(h2.Contribution.Amount.ToString(),"-10");
        Equal((next.Contribution.Amount+f2.Contribution.Amount+h2.Contribution.Amount).ToString(),"-1010");
        var doc=Guid.NewGuid();var adjustment=Guid.NewGuid();
        ImmutableArray<DocumentedCashEvent> events=[
            new DocumentedCashDocument(doc,1,first.EffectiveAt,[first.Id],[]),
            new DocumentedCashPayment(Guid.NewGuid(),2,first.EffectiveAt,first.Id,new(N("-490000"),R("usd"))),
            new DocumentedCashDocument(adjustment,3,next.EffectiveAt,[next.Id],[doc])];
        var state=LngCargoCash.Reconcile(cargo,[first,next],events,next.EffectiveAt);
        Equal(state.Payable.Amount.ToString(),"-1000");Equal(state.Paid.Amount.ToString(),"-490000");
        events=events.Add(new DocumentedCashAllocatedPayment(Guid.NewGuid(),4,next.EffectiveAt,new(N("-1000"),R("usd")),
            [new(next.Id,new(N("-1000"),R("usd")))]));
        Equal(LngCargoCash.Reconcile(cargo,[first,next],events,next.EffectiveAt).Payable.Amount.ToString(),"0");
        // A sale settles its independently selected load certificate, not the
        // later discharge certificate, and cash sign is independent of cargo.
        var sale=cargo with{TradeId=Guid.NewGuid(),InstrumentId=Guid.NewGuid(),Stage=LngCargoStage.Load,Direction=N("1")};
        Equal(Determine(sale,load,[]).RoundedTotal.Amount.ToString(),"500000");
        Reject("lng_cash_stage",()=>Determine(sale,original,[]));
        Reject("lng_cash_quality",()=>Determine(cargo,Certificate("982",1,quality:LngCertificateQuality.OffSpecification),[]));
        Reject("lng_cash_quality",()=>Determine(cargo,Certificate("982",1,quality:LngCertificateQuality.Unassessed),[]));
        Reject("lng_certificate_history",()=>LngCargoCash.ValidateCertificates([original,corrected with{PreviousId=Guid.NewGuid()}]));
        Reject("lng_certificate_history",()=>LngCargoCash.ValidateCertificates([original,corrected with{Revision=3}]));
        Reject("lng_certificate_stage",()=>LngCargoCash.ValidateCertificates([original with{Stage=LngCargoStage.Load}]));
        Reject("lng_cash_history",()=>Determine(cargo,original,[first]));
        Reject("lng_cash_history",()=>Determine(cargo,corrected,[first with{Contribution=new(N("-1"),R("usd"))}]));
        Reject("lng_cash_terms",()=>Determine(cargo with{Direction=default},original,[]));
        Reject("lng_cash_terms",()=>Determine(cargo with{Unit=new(R("usd"),R("other_quantity"),N("1"))},original,[]));
        var half=cargo with{Rate=N("0.0000001")};
        Equal(Determine(half,original,[]).RoundedTotal.Amount.ToString(),"0");
        Composition(inspect);
        Console.WriteLine("PASS LNG certified cash: N06 correction, independent retained fee Sides, load-settled sale, exact history and explicit quality/stage");
    }
    private static void Composition(Action<SidedInstrument,SideValuationContext>? inspect)
    {
        var fixture=new CommodityLookupFixture(31,monthly:true,multiplier:"1",commodity:"lng",basis:"gross_energy",dimension:"energy");
        var lookup=fixture.Swap(true,0).Floating.GenerateSchedule().Rows[0].Prices[0].Lookup!;
        ReferenceKey R(string code)=>new(fixture.Quote.Key.Revision,code);
        var energy=new QuantitySpecification(fixture.Quote.Quantity,R("lng"),R("gross_energy"),R("unit"),R("energy"));
        var assignment=new LngValuationAssignment(R("synthetic"),R("product"),energy,R("discharge"),R("discharge_custody"),R("utc"),lookup);
        var start=new DateTimeOffset(2041,1,4,0,0,0,TimeSpan.Zero);
        var cargo=new PhysicalLngCargoSide(Guid.NewGuid(),assignment,R("load"),R("load_custody"),start,start.AddDays(1),start.AddDays(10),start.AddDays(11),SyntheticSideCalendars.Physical());
        FixedSide Cash(string price)=>new(Guid.NewGuid(),new FlatPrice(new UnitPrice(ExactDecimal.Parse(price),PriceUnit.FromQuote(fixture.Quote))),fixture.Quote,cargo.UnitQuantity,
            [new(cargo.DateFrom,cargo.DateTo,start.AddDays(20),new(1,1),null){DeliveryCompletionAt=cargo.DischargeTo}],SyntheticSideCalendars.Dated(false));
        var incoterms=new LngIncoterms(R("2020"),new(R("cif"),R("2020")),R("named_place"));
        var contract=new LngCertifiedCashContract(LngCargoStage.Discharge,"full_cargo_certified_energy_v1","explicit_due_instant_v1",
            "explicit_per_determination_v1","currency_minor_units_to_even_v1",LngCargoStage.Discharge,LngCargoStage.Load,
            [new("freight",LngCargoStage.Discharge,LngCargoCashBasis.FixedPerCargo),new("handling",LngCargoStage.Discharge,LngCargoCashBasis.CertifiedEnergy)]);
        var forecast=new Quantity(ExactDecimal.Parse("49000"),energy.Key);
        var minus=ExactDecimal.Parse("-1");var one=ExactDecimal.Parse("1");
        var draft=new CertifiedLngInstrument(Guid.NewGuid(),cargo,Cash("10"),incoterms,one,minus,contract,forecast,[new(Cash("20000"),minus),new(Cash("0.1"),minus)]);
        var members=draft.Sides.Select(m=>{
            var definition=ScheduleDefinitionCompiler.Generate(m.Side);var bytes=BookedSideProgram.Compile(definition).Write();
            return new RetainedCertifiedLngMember(m.Side.Id,m.Coefficient,BookedSideProgram.Read(bytes,
                new(BookedSideProgram.Digest(bytes),definition.Manifest,definition.Family,definition.EconomicIdentity,definition.PricingBindingIdentity)),m.QuantityRatio);
        }).ToImmutableArray();
        var retained=new RetainedCertifiedLngInstrument(draft.Id,assignment,incoterms,contract,forecast,members);
        draft.ValidateBinding(forecast,null);retained.ValidateBinding(forecast,null);
        var snapshot=(fixture.Snapshot with{Selections=[..fixture.Snapshot.Selections.Select((s,n)=>s with{
            Observation=s.Observation with{Value=ExactDecimal.Parse(n%2==0?"11":"0")}})]}).WithKnowledge(Guid.NewGuid(),fixture.Snapshot.ValuationAt);
        var market=fixture.Model.Build(snapshot,cargo.DependenciesAt(snapshot));
        var discount=new ExplicitDiscounting(one,DiscountFactorSource.Undiscounted);
        Equal(draft.PV(SideValuationContext.ForPhysicalLng(market,market,discount,[assignment])).PresentValue.Scale(forecast.Amount).ToExactString(),"24100");
        Equal(retained.PV(retained.PrepareValuation(market,market,discount)).PresentValue.Scale(forecast.Amount).ToExactString(),"24100");
        inspect?.Invoke(draft,SideValuationContext.ForPhysicalLng(market,market,discount,[assignment]));
        inspect?.Invoke(retained,retained.PrepareValuation(market,market,discount));
        var freightPrice=members[2].Program.Document.Instructions.Single(i=>i.Output.Operation=="constant_price").Output.Parameters;
        Equal(freightPrice["numerator"],"20000");Equal(freightPrice["denominator"],"1");
        Reject("lng_quantity",()=>retained.ValidateBinding(new(ExactDecimal.Parse("49100"),forecast.Specification),null));
        Reject("lng_membership",()=>new RetainedCertifiedLngInstrument(Guid.NewGuid(),assignment,incoterms,contract,forecast,
            members.SetItem(2,new(members[2].SideId,minus,members[2].Program,null))));
    }
    private static void Equal(string actual,string expected){if(actual!=expected)throw new Exception($"Expected {expected}, received {actual}.");}
    private static void Reject(string code,Action action){try{action();throw new Exception("Accepted invalid LNG cash.");}catch(MarketDataException ex) when(ex.Code==code){}}
}
