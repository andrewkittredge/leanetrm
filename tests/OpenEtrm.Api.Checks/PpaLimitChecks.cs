using System.Collections.Immutable;
using OpenEtrm.Api;
using OpenEtrm.Shared.Temporal;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Power;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Rates;
using System.Text.Json;

internal static class PpaLimitChecks
{
    public static void Run()
    {
        var reference=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());var definitions=new DefinitionRevision(Guid.NewGuid(),Guid.NewGuid());
        ReferenceKey R(string code)=>new(reference,code);
        var clock=PowerClock.Capture(TimeZoneInfo.Utc);var one=ExactDecimal.Parse("1");
        var payment=new PaymentRule(PaymentFrequency.Monthly,PaymentDateRule.DayOfFollowingMonth,null,10,null,ShortMonth.Reject,DateRoll.Unadjusted,null,PaymentRule.Implementation);
        PpaInstrument Instrument(DateOnly first,DateOnly last,int minutes=60,bool capacity=false,bool peak=false,bool volume=false)
        {
            var delivery=new PpaDelivery(R("clock"),minutes,first,last);AssetKey[] assets=capacity||volume?[new(definitions,"asset_a"),new(definitions,"asset_b")]:[];
            var role=capacity?PpaRole.CapacityDelivery:PpaRole.EnergyDelivery;
            PpaQuantity quantity=capacity?new AccreditedQuantity([..assets]):volume?new VolumeQuantity([new(definitions,"source_a"),new(definitions,"source_b")],QuantityStage.Generated,R("mwh")):new ProfileQuantity(R("mw"),R("mwh"),new(peak?BlockMembership.Peak:BlockMembership.All,peak?new(7,23,false):null,[]));
            var schedule=new IntervalScheduleParameters(delivery,clock,capacity?IntervalScheduleCadence.OperatingMonths:IntervalScheduleCadence.NativeIntervals,
                capacity?null:quantity is ProfileQuantity p?p.Hours:new(BlockMembership.All,null,[]));
            var normalization=new PpaNormalization([..assets],R("mw"),assets.Length==0?PpaNormalizationPolicy.ContractUnit:PpaNormalizationPolicy.SumCapacityInForce);
            PpaSideTerms Terms(PpaQuantity q)=>new(delivery,q,R("usd"),new(one,R("mw")),payment,schedule,R(capacity?"mw_day":"mwh"),normalization,
                q is SlotQuantity linked?[..linked.Slots.Select(slot=>new ScheduleInputPort(slot,R(capacity?"mw_day":"mwh"),schedule))]:[]);
            Side physical=capacity?new CapacityDeliverySide(Guid.NewGuid(),Terms(quantity),R("mw_day"),"mw_day_per_operating_day_v1",SyntheticSideCalendars.Interval(Terms(quantity),false)):new PowerPhysicalSide(Guid.NewGuid(),Terms(quantity),R("node"),SyntheticSideCalendars.Interval(Terms(quantity),false));
            var cash=new FixedSide(Guid.NewGuid(),Terms(new SlotQuantity([new(role)])),new FlatPrice(new UnitPrice(one,new PriceUnit(R("usd"),R(capacity?"mw_day":"mwh"),one))),SyntheticSideCalendars.Interval(Terms(new SlotQuantity([new(role)])),false));
            return new(Guid.NewGuid(),definitions,reference,[new(new(role),physical,one),new(new(capacity?PpaRole.CapacityPayment:PpaRole.StrikePayment),cash,ExactDecimal.Parse("-1"))],false,"ppa_instrument_v2");
        }
        void Work(IEnumerable<(PpaInstrument,DeliveryCoverage)> scopes,ImmutableHashSet<DateOnly>? detail=null)=>PpaCompiler.Work(scopes,detail??[],_=>clock);
        void Refuse(Action action,string name){try{action();throw new Exception(name+" was admitted");}catch(MarketDataException e)when(e.Code=="ppa_limit"){Console.WriteLine("PASS PPA limits: "+name);}}
        var assets=Enumerable.Range(0,100).Select(n=>"synthetic_asset_"+n).ToArray();
        var sources=Enumerable.Range(0,100).Select(n=>"synthetic_source_"+n).ToArray();
        var dateRule=new PpaPaymentInput("monthly","day_of_following_month",null,10,null,"reject","unadjusted",null,PaymentRule.Implementation);
        var mixed=new PpaTermsInput(definitions.RevisionId,reference.CatalogId,reference.RevisionId,new("clock",15,"2000-01-01","2010-01-01"),
            "usd","mw",false,PpaInstrument.Implementation,assets,
            [new("energy_delivery",0,"1",new("energy",new("volume",sources,"generated",null,null,null,[],[]),dateRule,"node",null,null,null)),
             new("capacity_delivery",0,"1",new("capacity",new("accredited",[],null,null,null,null,[],assets),dateRule,null,null,null,
                new("mw_day",null,null,null,null,"mw_day_per_operating_day_v1")))]);
        PpaCompiler.PreflightWork([(mixed,"2000-01-01T00:00:00Z","2000-01-02T00:00:00Z","short_coverage")]);
        // Capacity adds a daily source; it cannot turn a separately declared
        // native generation source's ten-year, 100-asset work into daily work.
        Refuse(()=>PpaCompiler.PreflightWork([(mixed,"2000-01-01T00:00:00Z","2010-01-01T00:00:00Z","full_retained_term")]),
            "mixed native and capacity sources retain the complete native preparation budget");
        Refuse(()=>RetainedScheduleLimits.RequireFullPreparation(mixed,clock),
            "a short booking coverage cannot bypass the retained full-term source-preparation limit");
        var first=new DateTimeOffset(2000,1,1,0,0,0,TimeSpan.Zero);var coverage=new DeliveryCoverage(first,first.AddHours(250_000));
        var units=Enumerable.Range(0,4).Select(_=>(Instrument(new(2000,1,1),new(2030,1,1),volume:true),coverage)).ToArray();
        // Four distinct 250,000-hour, two-side schedules exactly equal2m evaluated
        // rows. Their two contributing assets do not double normalized side rows.
        Work(units);Work(units.Concat(units));
        Console.WriteLine("PASS PPA limits: exact two-million evaluated rows, multiple assets and duplicate unit reuse");
        Refuse(()=>Work(units.Skip(1).Prepend((units[0].Item1,new(coverage.From,coverage.To.AddHours(1))))),"one native interval above evaluated-row limit");
        var leap=Instrument(new(2032,1,1),new(2033,1,1));var year=new DeliveryCoverage(new(2032,1,1,0,0,0,TimeSpan.Zero),new(2033,1,1,0,0,0,TimeSpan.Zero));
        var months=Enumerable.Range(1,12).Select(m=>new DateOnly(2032,m,1)).ToImmutableHashSet();
        Work([(leap,year),(leap,year)],months);Console.WriteLine("PASS PPA limits: exactly35,136 returned rows count both bindings despite reused calculation");
        Refuse(()=>Work([(leap,year),(leap,year),(leap,year)],months),"returned-row overflow across repeated bindings");
        Work([(Instrument(new(2032,1,1),new(2033,1,1),15,capacity:true),year)],months);
        Console.WriteLine("PASS PPA limits: quarter-hour capacity still has24 monthly rows");
        var peak=Instrument(new(2032,1,1),new(2033,1,1),peak:true);
        Work(Enumerable.Repeat((peak,year),4),months);Console.WriteLine("PASS PPA limits: peak profile budgets selected hours instead of all-hours upper bound");
        var settlementSize=SettlementPreview.MaximumResponseBytes;
        if(PpaStore.Response(new{value=new string('x',settlementSize-12)},SettlementPreview.JsonOptions,settlementSize).Length!=settlementSize)throw new Exception("Settlement response boundary");
        Refuse(()=>PpaStore.Response(new{value=new string('x',settlementSize-11)},SettlementPreview.JsonOptions,settlementSize),"settlement response one byte over its independent bound");
        var size=PpaCompiler.MaximumResponseBytes;
        var exact=PpaStore.Response(new{value=new string('x',size-12)});
        if(exact.Length!=size)throw new Exception("Expected exact UTF-8 response boundary");
        Refuse(()=>PpaStore.Response(new{value=new string('x',size-11)}),"one serialized byte above response limit");
        Refuse(()=>PpaStore.Response(new{value=new string('\u00e9',size/6)}),"escaped non-ASCII bytes counted in response bound");
        FrameChoices();
        DiscountEvidence();
    }

    private static void FrameChoices()
    {
        // A selection list must not repeat a dense market's input pins for every
        // close. Equal timestamps can still identify distinct retained bundles.
        var pins=Enumerable.Range(0,8192).Select(_=>Guid.NewGuid()).ToImmutableArray();
        var at=new DateTimeOffset(2030,1,1,0,0,0,TimeSpan.Zero);
        var frames=Enumerable.Range(0,32).Select(n=>new InputFrame(Guid.NewGuid(),"Synthetic frame "+n,at,new(2030,1,1),pins,
            ImmutableDictionary<string,ImmutableArray<Guid>>.Empty.Add("synthetic_curve",pins),n%2==0?null:Guid.NewGuid())
        {
            OriginCloseId=n%2==0?Guid.NewGuid():null,
            Close=n%2==0?new("synthetic_session",1,new(2030,1,1),null):null,
            PpaBundle=n%2==0?null:new(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid()),
            SwapMarketSelections=ImmutableDictionary<Guid,ImmutableArray<Guid>>.Empty.Add(Guid.NewGuid(),pins)
        }).ToArray();
        var originalBytes=JsonSerializer.SerializeToUtf8Bytes(frames,PpaStore.Json).Length;
        if(originalBytes<=PpaCompiler.MaximumResponseBytes)throw new Exception("Dense frame choices must reproduce the original response limit.");
        var bytes=PpaStore.Response(PpaStore.FrameChoices(frames));
        using var document=JsonDocument.Parse(bytes);
        var choices=document.RootElement.EnumerateArray().ToArray();
        if(choices.Length!=frames.Length||bytes.Length>32*1024)throw new Exception("Frame choices lost entries or retained dense inputs.");
        string[] metadata=["id","name","at","businessDate","contextId","originCloseId","close","ppaBundle"];
        for(var n=0;n<frames.Length;n++)
        {
            var original=JsonSerializer.SerializeToElement(frames[n],PpaStore.Json);
            foreach(var field in metadata)
            {
                var before=original.TryGetProperty(field,out var value);var after=choices[n].TryGetProperty(field,out var selected);
                if(before!=after||before&&!JsonElement.DeepEquals(value,selected))throw new Exception("Frame choice changed metadata or ordering: "+field);
            }
            if(choices[n].EnumerateObject().Any(p=>!metadata.Contains(p.Name))||
                frames[n].ObservationIds!=pins||frames[n].CurveContracts["synthetic_curve"]!=pins||frames[n].SwapMarketSelections!.Single().Value!=pins)
                throw new Exception("Frame choices expose dense inputs or change the retained frame.");
        }
        Console.WriteLine($"PASS PPA frame choices: all 32 exact selections shrink from {originalBytes} to {bytes.Length} bytes without changing pins");
    }

    private static void DiscountEvidence()
    {
        // Two cash Sides, sixty monthly payments each, against a market
        // containing unrelated observations. Whole market snapshots must not be
        // repeated per payment merely to explain their discount factors.
        var definitions=new DefinitionRevision(Guid.NewGuid(),Guid.NewGuid());
        var reference=new ReferenceRevision(Guid.NewGuid(),Guid.NewGuid());
        var usd=new ReferenceKey(reference,"usd");var source=new ReferenceKey(reference,"synthetic_rates");
        var at=new DateTimeOffset(2030,1,1,0,0,0,TimeSpan.Zero);var date=new DateOnly(2030,1,1);
        var series=Enumerable.Range(0,400).Select(_=>new SeriesKey(definitions,Guid.NewGuid())).ToArray();
        var selected=series.Select(s=>new SelectedObservation(new(s,InputUse.Variable),new(new(definitions.CatalogId,Guid.NewGuid()),s,source,
            ObservationRole.Parameter,PublicationState.Final,at,ExactDecimal.Parse("0.04")))).ToImmutableArray();
        var snapshot=new MarketSnapshot(Guid.NewGuid(),definitions,at,at,InputSelectionPolicy.ExactPinnedFinalObservationsNoAgeFiltering,selected)
            .WithKnowledge(Guid.NewGuid(),at);
        var curve=new CurrencyDiscountCurve(Guid.NewGuid(),usd,new(new(definitions,"synthetic_usd"),usd,source,
            RateConventionSet.Parse("actual_365_fixed","simple","log_linear_discount","none","decimal_per_year"),
            [new("1M",series[0],date.AddMonths(1)),new("60M",series[1],date.AddMonths(60))],Guid.NewGuid(),1));
        var instrument=Guid.NewGuid();
        var payments=Enumerable.Range(0,2).SelectMany(_=>{
            var side=Guid.NewGuid();
            return Enumerable.Range(1,60).Select(month=>new PortfolioDiscountEvidence(instrument,new(side,month,at.AddMonths(month),usd),
                PaymentDiscount.Resolve(true,usd,date.AddMonths(month),snapshot,curve)){Ppa=true});
        }).ToImmutableArray();
        var repeatedBytes=JsonSerializer.SerializeToUtf8Bytes(new{receipt=new{discountInputs=payments}},PpaBreakEvenStore.Json).Length;
        if(repeatedBytes<=PpaCompiler.MaximumResponseBytes)throw new Exception("The synthetic response no longer reproduces the original byte-limit failure.");
        var bytes=PpaStore.Response(new{receipt=new{discountInputs=PpaBreakEvenStore.DiscountEvidence(payments)}},PpaBreakEvenStore.Json);
        if(bytes.Length>=PpaCompiler.MaximumResponseBytes)throw new Exception("Compact discount evidence exceeded the unchanged response budget.");
        using var document=JsonDocument.Parse(bytes);
        var evidence=document.RootElement.GetProperty("receipt").GetProperty("discountInputs");
        var contexts=evidence.GetProperty("snapshots");var curves=evidence.GetProperty("curves");
        if(contexts.GetArrayLength()!=1||curves.GetArrayLength()!=1||contexts[0].GetProperty("id").GetGuid()!=snapshot.Id||
            contexts[0].GetProperty("marketCutoff").GetDateTimeOffset()!=at||contexts[0].GetProperty("knowledge").GetProperty("contextId").GetGuid()!=snapshot.Knowledge!.ContextId||
            curves[0].GetProperty("definition").GetProperty("tenors").GetArrayLength()!=2)
            throw new Exception("Discount contexts and complete rate definitions must be retained once.");
        var projected=evidence.GetProperty("payments").EnumerateArray().ToArray();
        if(projected.Length!=payments.Length)throw new Exception("Every payment must retain its exact discount evidence.");
        for(var n=0;n<payments.Length;n++)
        {
            var input=projected[n].GetProperty("input");var original=payments[n];
            if(projected[n].GetProperty("instrumentId").GetGuid()!=original.InstrumentId||
                input.GetProperty("factor").GetString()!=original.Input.Factor.ToString()||
                input.GetProperty("snapshotId").GetGuid()!=snapshot.Id||input.GetProperty("mappingId").GetGuid()!=curve.Id||
                !JsonElement.DeepEquals(input.GetProperty("pillars"),JsonSerializer.SerializeToElement(original.Input.Pillars,PpaBreakEvenStore.Json))||
                !JsonElement.DeepEquals(input.GetProperty("timing"),JsonSerializer.SerializeToElement(original.Input.Timing,PpaBreakEvenStore.Json))||
                !JsonElement.DeepEquals(input.GetProperty("source"),JsonSerializer.SerializeToElement(original.Input.Source,PpaBreakEvenStore.Json))||
                input.TryGetProperty("snapshot",out _)||input.TryGetProperty("definition",out _))
                throw new Exception("Compact discount evidence changed a payment factor, input or timing.");
        }
        var changedSnapshot=snapshot.WithKnowledge(Guid.NewGuid(),at.AddSeconds(1));
        var conflicting=payments[0] with{Input=PaymentDiscount.Resolve(true,usd,date.AddMonths(1),changedSnapshot,curve)};
        try{PpaBreakEvenStore.DiscountEvidence([payments[0],conflicting]);throw new Exception("Conflicting knowledge was collapsed into one snapshot.");}
        catch(MarketDataException e)when(e.Code=="ppa_discount_evidence"){}
        var equalCurve=curve with{Definition=curve.Definition with{Tenors=[..curve.Definition.Tenors]}};
        var same=payments[0] with{Input=PaymentDiscount.Resolve(true,usd,date.AddMonths(1),snapshot,equalCurve)};
        PpaBreakEvenStore.DiscountEvidence([payments[0],same]);
        var differentCurve=curve with{Definition=curve.Definition with{Tenors=[curve.Definition.Tenors[0] with{Label="different_label"},curve.Definition.Tenors[1]]}};
        var different=payments[0] with{Input=PaymentDiscount.Resolve(true,usd,date.AddMonths(1),snapshot,differentCurve)};
        try{PpaBreakEvenStore.DiscountEvidence([payments[0],different]);throw new Exception("Conflicting curve contents were collapsed into one definition.");}
        catch(MarketDataException e)when(e.Code=="ppa_discount_evidence"){}
        Console.WriteLine($"PASS PPA limits: 120 monthly discount inputs with 400 market observations shrink from {repeatedBytes} to {bytes.Length} bytes");
    }
}
