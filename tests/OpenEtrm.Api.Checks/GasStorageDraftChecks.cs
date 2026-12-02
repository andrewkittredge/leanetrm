using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using OpenEtrm.Api;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Gas;

static class GasStorageDraftChecks
{
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static JsonElement Row(object value)=>JsonSerializer.SerializeToElement(value,Json);
    private static JsonElement Dates(JsonElement row,int month)
    {
        var result=JsonNode.Parse(row.GetRawText())!;var start=new DateOnly(2040,2,1).AddMonths(month);
        result["delivery_from"]=start.ToString("yyyy-MM-dd");result["delivery_to"]=start.AddMonths(1).ToString("yyyy-MM-dd");
        return JsonSerializer.SerializeToElement(result);
    }
    private static void Require(bool value,string message){if(!value)throw new Exception(message);}
    private static void Reject(string code,Action calculate)
    {try{calculate();throw new Exception("Expected "+code);}catch(MarketDataException error)when(error.Code==code){}}
    internal static void Run()
    {
        var f=PreviewDataChecks.Fixture(12);
        f.Definitions["contracts"]=[..f.Definitions["contracts"].Select(Dates)];
        f.References["futures_series"]=[..f.References["futures_series"].Select(Dates)];
        f.References["clock_rules"]=[Row(new{code="storage_test_utc",kind="fixed_offset",fixed_offset_seconds=0,iana_zone=(string?)null,tzdb_version=(string?)null})];
        var observations=f.Observations.Select(row=>{var node=JsonNode.Parse(row.GetRawText())!;node["value"]="100";return JsonSerializer.SerializeToElement(node);}).ToImmutableArray();
        var data=new PreviewData(f.Manifest,f.Definitions,f.References,observations);
        var terms=Row(new{definitionRevisionId=f.Manifest.RevisionId,referenceCatalogId=f.Manifest.ReferenceCatalogId,referenceRevisionId=f.Manifest.ReferenceRevisionId,
            quantity="quantity",injectionCurve="future",withdrawalCurve="future",minimumInventory="0",maximumInventory="1000",
            ratchets=new[]{new{lower="0",upper="1000",maximumDailyInjection="1000",maximumDailyWithdrawal="1000"}},
            injectionFuel="0",withdrawalFuel="0",ratchetBasis=GasStorageEntitlement.OpeningInventoryBand,flowPolicy=GasStorageEntitlement.SingleDirection,fuelBasis=GasStorageEntitlement.InKindAtPoint,
            openingInventory="100",terminalMinimum="0",terminalMaximum="0",injectionCharge="0.2",withdrawalCharge="0.3",monthlyCapacityCharge="0.05",
            termFrom="2040-02-01",termTo="2041-02-01",clock="storage_test_utc",dayStartMinute=0,
            paymentRule=new{frequency="monthly",rule="days_after_period_end",days=20,dayOfMonth=(int?)null,dayBasis="calendar_days",shortMonth=(string?)null,
                adjustment="unadjusted",calendar=(string?)null,implementation="monthly_payment_date_rules_v1"}}).Deserialize<GasStorageTermsInput>(Json)!;
        var id=Guid.NewGuid();
        var compiled=GasStorageStore.Compile(data,f.Frame,terms,id,ExactDecimal.Parse("1.3"),ExactDecimal.Parse("0.7"));
        Require(compiled.Prepared.InstrumentId==id&&compiled.Prepared.Days.Length==366,"an annual leap term retains every gas day");
        Require(compiled.Contract.Days.Select(d=>d.Injection.Contract).Distinct().Count()==12,"daily scheduling maps to exactly twelve explicitly delivering monthly contracts");
        var result=GasStorageDraft.Price(data,f.Frame,compiled.Contract,id,new(GasStoragePlanProposals.RangeImplementation,"10"),default);
        Require(result.Objective=="10040"&&result.PresentValue=="9440","draft PV includes physical-price adjustments, flow fees and twelve original monthly capacity charges exactly once");
        Require(result.Plan.Days.Aggregate(default(ExactDecimal),(sum,d)=>sum+d.Day.Withdrawal.Amount).ToString()=="100","the admitted daily plan liquidates exactly the stated opening amount");
        Reject("gas_storage_search",()=>GasStorageDraft.Price(data,f.Frame,compiled.Contract,id,new("missing","10"),default));
        foreach(var step in new string?[]{null,""," "})
            Reject("gas_storage_step",()=>GasStorageDraft.Price(data,f.Frame,compiled.Contract,id,new(GasStoragePlanProposals.RangeImplementation,step!),default));
        Reject("gas_storage_started",()=>GasStorageDraft.Price(data,f.Frame with{At=compiled.Contract.Opening.At},compiled.Contract,id,new(GasStoragePlanProposals.RangeImplementation,"10"),default));
        Reject("gas_storage_contract",()=>GasStorageStore.Compile(data,f.Frame,terms with{TermTo="2041-03-01"},id,default,default));
        Console.WriteLine("PASS storage draft: complete annual daily/monthly coverage, exact Side PV and explicit search; missing coverage and started legacy terms refuse");
    }
}
