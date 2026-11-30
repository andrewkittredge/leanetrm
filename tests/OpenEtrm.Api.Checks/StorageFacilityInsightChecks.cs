using System.Text.Json;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Physical;

// What a facility's row in the directory and its drawings state, from its native facts and measured assessment.
internal static class StorageFacilityInsightChecks
{
    private static readonly DateTimeOffset From=DateTimeOffset.Parse("2032-03-14T08:00:00.000000Z");
    private static readonly ReferenceKey Unit=new(new(Guid.NewGuid(),Guid.NewGuid()),"synthetic_quantity");
    private static readonly StorageFacilityStore.DisplayLabels Labels=new("Synthetic gas","E_A","synthetic_measured_basis",[new("point-a","Northern pipeline / Storage entry")]);
    private static Quantity Q(string value)=>new(ExactDecimal.Parse(value),Unit);

    internal static void Run()
    {
        Summaries();
        GoverningVersion();
        Drawings();
    }

    private static StorageFacilityRules Rules(string minimum,string maximum,string rate)=>new(Guid.NewGuid(),StorageFacilityRules.Version,Unit,[Guid.NewGuid()],Q(minimum),Q(maximum),
        [new(Q(minimum),Q(maximum),Q(rate),Q(rate))],StorageFacilityRules.TotalPhysical,StorageFacilityRules.ElapsedHour,StorageFacilityRules.SeparateDirections,StorageFacilityRules.NoLoss);

    private static StorageFacilityAssessmentRead Measured(StorageFacilityRules rules,string opening,string? injected)
    {
        var coverage=new StorageFacilityCoverage(Guid.NewGuid(),From,From.AddHours(1),"measured",StorageFacilityCoverage.CompleteActual);
        var assessment=StorageFacilityOperations.Assess(rules,new(Guid.NewGuid(),From,Q(opening)),From,From.AddHours(1),
            injected is null?[]:[new(Guid.NewGuid(),rules.Ports[0],From,From.AddHours(1),"inject",Q(injected))],coverage);
        return new(assessment.Constraint,assessment,null);
    }

    // A rule version as the native read retains it in its bundles: the range as numbers at the column's scale, the bands trimmed.
    private static object Bundle(Guid id,int revision,string minimum,string maximum,string rate)=>new{
        version=new{id,revision,reference_catalog_id=Unit.Revision.CatalogId,reference_revision_id=Unit.Revision.RevisionId,quantity_code="synthetic_quantity",
            minimum=decimal.Parse(minimum+".000000"),maximum=decimal.Parse(maximum+".000000")},
        ratchets=new[]{new{lower=minimum,upper=maximum,injectionPerHour=rate,withdrawalPerHour=rate}}};
    private static object Bundle(StorageFacilityRules rules,int revision,string minimum,string maximum,string rate)=>Bundle(rules.VersionId,revision,minimum,maximum,rate);

    // The current definition is revision 3 with the range given; bundles are the rule versions visible to the read.
    private static JsonElement Facts(string minimum,string maximum,object[] bundles,object? plan=null,bool reassess=false,bool corrected=false,object? planAssessment=null)=>JsonSerializer.SerializeToElement(new{
        version=new{id=Guid.NewGuid(),revision=3,reference_catalog_id=Unit.Revision.CatalogId,reference_revision_id=Unit.Revision.RevisionId,quantity_code="synthetic_quantity",minimum,maximum,clock_code="synthetic_clock"},
        ports=new[]{new{pipeline_code="SYN-PIPE",point_code="STOR-B"},new{pipeline_code="SYN-PIPE",point_code="STOR-A"}},
        ratchets=new[]{new{lower=minimum,upper=maximum,injectionPerHour="25",withdrawalPerHour="40"}},
        versionBundles=bundles,coverage=new{through_at="2032-03-14T09:00:00+00:00"},
        plan,planAssessment,requiresReassessment=reassess,linkedSourceCorrection=corrected});

    // A facility measured under the same range as its current definition.
    private static JsonElement Assessed(string minimum,string maximum,string rate,string opening,string? injected,out StorageFacilityAssessmentRead measured)
    {
        var rules=Rules(minimum,maximum,rate);measured=Measured(rules,opening,injected);
        return Facts(minimum,maximum,[Bundle(rules,3,minimum,maximum,rate)]);
    }

    private static JsonElement Summary(JsonElement facts,StorageFacilityAssessmentRead? measured)=>
        JsonSerializer.SerializeToElement(StorageFacilityStore.Summary(facts,measured,Labels),GasOwnedOperations.Json);

    private static void Expect(bool condition,string message){if(!condition)throw new Exception(message);}
    private static string? Text(JsonElement row,string name)=>row.GetProperty(name).ValueKind==JsonValueKind.Null?null:row.GetProperty(name).ToString();

    private static void Summaries()
    {
        var within=Summary(Assessed("0","1000","100","100","50",out var a),a);
        Expect(Text(within,"assessment")=="within_limit"&&within.GetProperty("breaches").GetInt32()==0,"A measured window within its limits reads as within limits with no breaches.");
        Expect(Text(within,"closing")=="150"&&Text(within,"headroom")=="850","Opening 100 and 50 injected leave 150, 850 below the maximum 1000.");
        Expect(Text(within,"fillPercent")=="15","150 of a 0 to 1000 range is 15% full.");
        Expect(Text(within,"quantity")=="synthetic_quantity"&&Text(within,"minimum")=="0"&&Text(within,"maximum")=="1000","The row states its exact quantity basis and range, without the column's trailing zeros.");
        Expect(within.GetProperty("points").EnumerateArray().Select(p=>p.GetString()).SequenceEqual(["SYN-PIPE / STOR-A","SYN-PIPE / STOR-B"]),"The row names each pipeline point once, in order.");
        Expect(Text(within,"quantityName")=="Synthetic gas"&&Text(within,"unit")=="E_A"&&Text(within,"basis")=="synthetic_measured_basis"&&within.GetProperty("pointLabels")[0].Text("value")=="point-a",
            "Readable names and the exact declared unit accompany, rather than replace, the quantity and point identities.");
        Expect(Text(within,"measuredThrough")=="2032-03-14T09:00:00.000000Z","The row states when its measured window ends.");
        Expect(Text(within,"plan")=="none"&&Text(within,"source")=="exact"&&Text(within,"reason") is null,"Without a plan or a corrected source, the row says so and gives no reason.");

        // 60 injected in one hour against 25 an hour is one breached interval.
        var breached=Summary(Assessed("0","1000","25","100","60",out var b),b);
        Expect(Text(breached,"assessment")=="breached"&&breached.GetProperty("breaches").GetInt32()==1,"A measured rate above its ratchet is one breached interval.");
        Expect(Text(breached,"closing")=="160","A breach is a fact: the measured closing level is still stated.");

        // The fill rounds once, half to even, to one decimal for display only.
        var third=Summary(Assessed("0","3000","100","1000",null,out var c),c);
        Expect(Text(third,"fillPercent")=="33.3"&&Text(third,"headroom")=="2000","1000 of 3000 is 33.3% full with 2000 of headroom.");
        var tie=Summary(Assessed("0","4000","1000","490",null,out var d),d);
        Expect(Text(tie,"fillPercent")=="12.2","490 of 4000 is exactly 12.25%, which rounds half to even to 12.2, not 12.3.");
        var below=Summary(Assessed("100","1100","100","50",null,out var e),e);
        Expect(Text(below,"fillPercent")=="-5"&&Text(below,"headroom")=="1050"&&Text(below,"assessment")=="breached","50 in a 100 to 1100 range is -5% full and a breach of the minimum.");

        var unassessed=Summary(Facts("0","1000",[]),null);
        Expect(Text(unassessed,"assessment")=="unassessed"&&Text(unassessed,"closing") is null&&Text(unassessed,"fillPercent") is null&&Text(unassessed,"headroom") is null&&Text(unassessed,"measuredThrough") is null,
            "Without a measured assessment no level, fill, headroom or measured window is stated.");
        var reason="Select dated opening evidence before assessing total physical inventory.";
        var unavailable=Summary(Facts("0","1000",[]),new(FacilityConstraintState.Unassessed,null,reason));
        Expect(Text(unavailable,"assessment")=="unassessed"&&Text(unavailable,"reason")==reason&&Text(unavailable,"measuredThrough") is null,"An unavailable assessment carries the backend's reason and no measured window.");

        Expect(Text(Summary(Facts("0","1000",[],plan:new{id=Guid.NewGuid()}),null),"plan")=="chosen","A retained plan reads as chosen.");
        Expect(Text(Summary(Facts("0","1000",[],plan:new{id=Guid.NewGuid()},reassess:true),null),"plan")=="reassessment_required","A plan whose inputs changed needs reassessment.");
        Expect(Text(Summary(Facts("0","1000",[],corrected:true),null),"source")=="reconciliation_required","A corrected linked source needs reconciliation.");
    }

    // A facility redefined after its measured window: the row states the range its closing level was judged under, never the newer one.
    private static void GoverningVersion()
    {
        var pinned=Rules("0","1000","100");var measured=Measured(pinned,"100","50");
        var facts=Facts("0","500",[Bundle(pinned,1,"0","1000","100"),Bundle(Guid.NewGuid(),3,"0","500","25")]);
        var row=Summary(facts,measured);
        Expect(Text(row,"maximum")=="1000"&&Text(row,"headroom")=="850"&&Text(row,"fillPercent")=="15"&&row.GetProperty("rulesRevision").GetInt32()==1,
            "Closing 150 judged under revision 1's 0 to 1000 range has 850 of headroom and is 15% full, whatever revision 3 says.");
        var drawing=JsonSerializer.SerializeToElement(StorageFacilityStore.Drawing(facts,measured),GasOwnedOperations.Json);
        var path=drawing.GetProperty("measured");
        Expect(Text(path,"maximum")=="1000"&&path.GetProperty("rulesRevision").GetInt32()==1&&path.GetProperty("edges").EnumerateArray().Select(e=>e.GetString()).SequenceEqual(["1000"]),
            "The measured path is drawn against the range and band edges it was judged under.");
        var ratchets=drawing.GetProperty("ratchets");
        Expect(ratchets.GetProperty("rulesRevision").GetInt32()==1&&ratchets.GetProperty("bands")[0].GetProperty("injectionPerHour").GetString()=="100",
            "The ratchets drawn beside a measured closing level are the bands it was judged under.");
    }

    private static void Drawings()
    {
        var pinned=Rules("0","1000","25");var planned=Guid.NewGuid();
        var witness=new{rulesVersion=planned,from="2032-03-14T08:00:00.000000Z",through="2032-03-14T10:00:00.000000Z",intervals=new[]{
            new{from="2032-03-14T08:00:00.000000Z",through="2032-03-14T09:00:00.000000Z",opening=new{n="100",d="1"},closing=new{n="1001",d="3"},injectionPerHour=new{n="701",d="3"},withdrawalPerHour=new{n="0",d="1"}},
            new{from="2032-03-14T09:00:00.000000Z",through="2032-03-14T10:00:00.000000Z",opening=new{n="1001",d="3"},closing=new{n="200",d="1"},injectionPerHour=new{n="0",d="1"},withdrawalPerHour=new{n="401",d="3"}}}};
        var drawing=JsonSerializer.SerializeToElement(StorageFacilityStore.Drawing(Facts("0","1000",[Bundle(pinned,2,"0","1000","25"),Bundle(planned,3,"0","2000","700")],
            plan:new{id=Guid.NewGuid()},planAssessment:witness),Measured(pinned,"100","60")),GasOwnedOperations.Json);
        Expect(Text(drawing,"quantity")=="synthetic_quantity","A drawing states its quantity basis.");
        var band=drawing.GetProperty("ratchets").GetProperty("bands")[0];
        Expect(Text(band,"upper")=="1000"&&Text(band,"injectionPerHour")=="25"&&Text(band,"withdrawalPerHour")=="25","A drawing carries the governing ratchet bands exactly.");
        var measured=drawing.GetProperty("measured");
        Expect(Text(measured,"from")=="2032-03-14T08:00:00.000000Z"&&Text(measured,"through")=="2032-03-14T09:00:00.000000Z"&&Text(measured,"minimum")=="0","The measured path keeps its exact window and range.");
        var interval=measured.GetProperty("intervals")[0];
        Expect(Text(interval,"opening")=="100"&&Text(interval,"closing")=="160"&&Text(interval,"injectionPerHour")=="60"&&Text(interval,"withdrawalPerHour")=="0",
            "Each measured interval carries the assessor's exact levels and rates.");
        Expect(interval.GetProperty("violations").EnumerateArray().Select(v=>v.GetString()).SequenceEqual(["injection_rate"]),"A breached interval names its constraint.");
        Expect(Text(interval,"breach")=="Injection rate exceeded","A breached interval states its breach in the reader's terms.");
        var plan=drawing.GetProperty("plan");
        Expect(Text(plan,"maximum")=="2000"&&plan.GetProperty("rulesRevision").GetInt32()==3,"A plan path is drawn against the range its witness was assessed under.");
        var steps=plan.GetProperty("intervals");
        Expect(Text(steps[0],"closing")=="1001/3"&&Text(steps[1],"withdrawalPerHour")=="401/3"&&Text(steps[1],"closing")=="200","A plan path carries its witness's exact ratios.");
        var bare=JsonSerializer.SerializeToElement(StorageFacilityStore.Drawing(Facts("0","1000",[]),null),GasOwnedOperations.Json);
        Expect(bare.GetProperty("measured").ValueKind==JsonValueKind.Null&&bare.GetProperty("plan").ValueKind==JsonValueKind.Null,"Without an assessment or plan no path is drawn.");
        Expect(bare.GetProperty("ratchets").GetProperty("rulesRevision").GetInt32()==3,"Without an assessment the current definition's bands are drawn.");
        var missing=Rules("0","1000","25");
        try{StorageFacilityStore.Summary(Facts("0","1000",[]),Measured(missing,"100",null),Labels);throw new Exception("A measured assessment whose rule version is not retained must be refused, not drawn against another version.");}
        catch(MarketDataException error)when(error.Code=="storage_facility_source"){}
    }
}
